# Spike B: the viewer's drawing

*Written 14 November 2026. The spike's code and raw results are on the `spike/b-viewer-drawing` branch, under
`spikes/B` (not merged); every number below comes from a file in `spikes/B/GlProbe/results` or
`spikes/B/Viewer/results`, each with a screenshot of the frame it measured, except the cross-adapter figures in
finding 9, from runs whose files were later replaced.*

## The question

C19: how should the viewer draw? Candidate A was an Avalonia OpenGL control using only WebGL2's subset of OpenGL ES 3.0,
so that one control draws on the desktop and in the browser. Candidate B was a TypeScript viewer over WebGL2.

## The answer in short

- **Candidate A as written fails in the browser.** Avalonia 12.1.6's browser platform has no OpenGL support for
  controls: `OpenGlControlBase` never gets a context there ("Unable to locate
  `IPlatformGraphicsOpenGlContextFactory`"), with software WebGL or a real GPU alike, and `Avalonia.Browser.dll`
  doesn't contain that factory at all.
- **A variant, A2, works, and works well.** The viewer stays C# on Avalonia. On the desktop it draws with
  `OpenGlControlBase`; in the browser, Avalonia hosts a `<canvas>` of the viewer's own (`NativeControlHost`), and C#
  drives that canvas's WebGL2 context through a thin JavaScript layer. Shaders (GLSL ES 3.00), camera, picking and the
  scene are shared; only a small drawing interface (`IGl`, 19 calls) has two implementations.
- **Both heads draw a 1.2 million-triangle Kerf scene with its edges at the display's 60 Hz** on an RTX 5060 Ti, and
  the browser does on the integrated AMD GPU too. Picking on the CPU (C18) takes microseconds.
- **The same browser build runs in a VS Code webview,** at 60 fps on the big scene, so A2 also covers the VS Code
  viewer.
- **What A2 costs:** anything drawn over the view must be drawn by the viewer (the canvas covers Avalonia: "airspace");
  the browser head needs the `wasm-tools` workload; building the picking tree is 12× slower in the browser; and on a
  weak GPU the desktop path has less headroom than Chrome's.

Candidate B wasn't built: A2 met every measure the roadmap set, so there was nothing for B to rescue. The decision on
C19 is the owner's.

## How it was measured

**Machine:** Windows 11 Pro (build 26300); AMD Radeon integrated graphics (driver 32.0.21042.62) and an NVIDIA GeForce
RTX 5060 Ti (32.0.16.1088); one ASUS PA279CV, 3840 × 2160 at 60 Hz, 150% scaling. .NET SDK 10.0.400 with the
`wasm-tools` workload, Avalonia 12.1.6, Kerf.Modeling 0.6.0, Chrome 157.

**Scenes** (made by `Spike.SceneGen` with Kerf):

- *part*: a maker's bracket (a filleted plate with a boss, a bore, four holes and a slot; 22 faces, volume 32,811 mm³,
  valid), meshed at Kerf's default tolerance: 3,836 triangles, 997 edge segments.
- *big*: the same part meshed at 0.0019 mm, 16 copies in a grid: 1,198,912 triangles, 687,984 vertices, 88,384 edge
  segments, 352 faces, 35 MB.

**The benchmark** (the same script in both heads): load the scene, build the tree, upload, then press at the centre of
the view (which picks the orbit's pivot) and drag in a circle for 360 frames, orbiting with a hover pick every frame;
then 30 frames each followed by a one-pixel read-back, which waits for the GPU and so times its work. Frames are
drawn 4× multisampled into a 24-bit depth, 8-bit stencil buffer in both heads. The viewport was about 1,900 × 1,250
device pixels. Desktop runs used a real window; browser runs a real Chrome window.

**Choosing the GPU:** Windows' per-app preference for the spike's own `.exe` on the desktop, and Chrome's
`--force_high_performance_gpu` or `--force_low_power_gpu`. For the integrated-GPU runs the AMD output was made the main
display, so no frame had to cross between GPUs (when it did, the desktop's frame rate halved; see below).

## Results

### Step 0: does an OpenGL control get a context, with depth and stencil?

A probe drew overlapping quads and read the pixels back, rather than trusting bit counts.

| | Desktop, ANGLE (Avalonia's default) | Desktop, WGL | Browser |
|---|---|---|---|
| Context | OpenGL ES 3.0 over Direct3D 11 | OpenGL 4.0 core | **none** (no context factory) |
| Avalonia's framebuffer | 16-bit depth, **no stencil**: depth test passes, stencil fails | the same | – |
| A framebuffer of our own (RGBA8, DEPTH24_STENCIL8) | complete; depth and stencil pass | the same | – |

So even on the desktop the viewer must draw into a framebuffer of its own to have a stencil (for section caps) and
copy the result into Avalonia's.

### Candidate A2 in the browser: the probe

Our own canvas got a WebGL2 context with 24-bit depth, 8-bit stencil and 4× multisampling; both pixel tests passed. A
call from C# into JavaScript costs 0.23 µs empty, 0.3 µs for a typical WebGL call, 3.5 µs to pass a matrix (as an
array of numbers; the viewer passes raw floats instead). A frame of the viewer makes about 20 such calls; with its
hover pick, a frame takes under 0.2 ms of CPU (median).

### The viewer: the big scene (1.2 million triangles and 88,000 edge segments)

| Head | GPU | Orbit frame rate | Frame interval p95 | GPU per frame (median) | CPU per frame (median) | Pick during the orbit (median / p95 / max) |
|---|---|---|---|---|---|---|
| Desktop (ANGLE) | RTX 5060 Ti | **60 fps** | 17.3 ms | 0.57 ms | 0.07 ms | 7 / 25 / 56 µs |
| Desktop (WGL) | RTX 5060 Ti | 40 fps | 31.7 ms | 0.79 ms | 0.02 ms | 8 / 30 / 84 µs |
| Desktop (ANGLE) | AMD integrated | **32 fps** | 34.3 ms | 7.4 ms | 0.07 ms | 7 / 15 / 50 µs |
| Browser (Chrome) | RTX 5060 Ti | **60 fps** | 16.7 ms | 0.93 ms | 0.18 ms | 40 / 295 / 1,220 µs |
| Browser (Chrome) | AMD integrated | **60 fps** | 16.7 ms | 11.9 ms* | 0.17 ms | 30 / 200 / 1,925 µs |

\* The browser's figure includes Chrome's own work around the read-back, so it isn't directly comparable with the
desktop's. The browser's AMD runs were made before the browser head took its orbit speed from the display's scaling,
so their camera went further round (ending beneath the model); every triangle is drawn either way.

| Head | Load and parse | Build the picking tree | Upload to the GPU |
|---|---|---|---|
| Desktop | 113 ms | **0.71 s** (744,971 nodes, depth 24) | 6 ms |
| Browser (interpreted WebAssembly) | 1.46 s | **8.6 s** | 20 ms |

### The viewer: the part (3,836 triangles)

Every head and GPU drew it at 57.5–60 fps, except WGL at 39 fps. GPU time was 0.3–0.9 ms (3.9 ms in the browser on the
AMD GPU). Picks took 0.5–1.5 µs on the desktop and about 10 µs in the browser (median, over the model).

### Picking is right

Every report checks the tree against a brute-force cast on 5 rays, and they always agreed. Unit tests check 2,000 rays
on the part against brute force, that orbiting keeps the pivot fixed on screen, that the view never rolls or flips over
the pole, and that zooming never passes the point it zooms to.

## Findings

1. **Avalonia's browser platform can't host an OpenGL control** (12.1.6). It draws its own UI with WebGL through
   Skia, but doesn't share that context. No plans to add it were found.
2. **A2 is cheap in the browser.** The JavaScript layer costs about 0.2 ms a frame; the GPU does the rest, as it would
   natively. Uploading 35 MB of mesh took 20 ms.
3. **Airspace.** The canvas covers anything Avalonia draws over it (`document.elementFromPoint` at an Avalonia overlay
   returns the canvas), and Avalonia doesn't receive the canvas's pointer events, so webgl.js forwards them to C#. The
   view cube, the pivot marker, the toolbar near the selection and highlights must be drawn by the viewer itself, or
   as HTML in the browser. On the desktop there's no such limit, so to behave the same in both heads the viewer should
   draw its own overlays everywhere.
4. **The browser head needs the `wasm-tools` workload.** Avalonia links SkiaSharp's and HarfBuzz's native libraries
   into `dotnet.wasm`; without the workload they are left out and the app stops at start-up (SkiaSharp's type
   initialiser fails). Kerf's own WebAssembly demo didn't need it because it has nothing native. This applies to
   spike A and to continuous integration too.
5. **Picking on the CPU (C18) is fast enough everywhere.** Hovering over 1.2 million triangles costs microseconds on
   the desktop and tens of microseconds in the browser, with occasional spikes to 1–2 ms there (probably the garbage
   collector or the interpreter tiering up). That is well inside a 16.7 ms frame.
6. **Building the tree is slow in the browser:** 8.6 s for 1.2 million triangles, against 0.71 s on the desktop. For
   typical maker models (thousands to tens of thousands of triangles) it's tens of milliseconds, but a big model needs
   the build off the UI thread, built per item as items arrive, a cheaper build (binned SAH here; a midpoint split is
   quicker), or AOT. Spike A's threading answer decides which.
7. **On a weak GPU the desktop path has less headroom than Chrome's.** On the AMD GPU the big scene runs at 32 fps on
   the desktop but 60 in Chrome. Without the extra framebuffer and copy it reaches about 51 fps (drawing straight
   into Avalonia's framebuffer, without multisampling or a stencil), and multisampling itself costs little (one
   sample: 34 fps). So the cost is the extra framebuffer and copy on top of Avalonia's own compositing. The part, a
   typical maker's model, was unaffected (57.5 fps). Worth a look later: Avalonia's newer composition-surface
   interop, or drawing without an intermediate framebuffer where no stencil is needed.
8. **WGL presents at about 40 fps** even with under a millisecond of GPU work, against ANGLE's 60. Keep Avalonia's
   default (ANGLE) on Windows.
9. **A GPU other than the display's halves the desktop's frame rate.** With the window on the NVIDIA display and the
   app on the AMD GPU, the part ran at 30–43 fps with about 1 ms of GPU work (three runs; their files were replaced by
   the fair runs above, so this figure is from the session's notes). A laptop that draws on its discrete GPU and
   shows on the integrated one does this all the time, so it's worth checking on such a laptop.

## Hosting elsewhere

**VS Code: it works.** A small extension (`spikes/B/vscode-host`, plain JavaScript) opens the viewer's published
browser build, unchanged apart from the points below, in a webview. In VS Code 1.146 (Electron 43, Chromium 150) on the
RTX 5060 Ti, both scenes ran at **60 fps** (frame interval p95 16.9 ms on the big one), with a WebGL2 context of 24-bit
depth, 8-bit stencil and 4× multisampling, GPU time 1.2 ms a frame on the big scene, no GL errors, picks agreeing with
brute force, and the same picture as Chrome and the desktop. Building the tree took 8.8 s, as in Chrome. What hosting
needed:

- **A `<base>` tag** pointing at the extension's files (`asWebviewUri`), so the import map, `_framework/` and `scenes/`
  resolve there, and the files under the webview's `localResourceRoots`.
- **Fetching files from JavaScript, not .NET.** Webview files come from `https://file%2B.vscode-resource.vscode-cdn.net/…`,
  and .NET's `Uri` rejects that host name (`net_uri_BadHostName`), so `HttpClient` can't be used; the browser head reads
  scenes with `fetch` and copies the bytes into .NET in one call.
- **Messages instead of a server:** reports and the screenshot go to the extension through `acquireVsCodeApi()`.
- **No cross-origin isolation, as reported:** timers in the webview are coarse (100 µs steps, so its pick timings are
  too coarse to quote) and there's no `SharedArrayBuffer`. A2's single-threaded build doesn't need it, but a
  multithreaded one (spike A) couldn't run in a webview.
- **For automation:** a terminal inside VS Code inherits the extension host's `VSCODE_*` variables, and a VS Code
  started with them exits at once; and a VS Code with an update waiting refuses to start a second instance.

**Bento.** Bento is Avalonia on the desktop, so the desktop viewer is one control (`DesktopViewer` with its
`ViewerSession`) once Bento moves from Avalonia 11.2.3 to 12 (C4). The control has no dependence on Swarf's sheet, as
C17 requires. Bento's browser build (`Bento.Web`) isn't Avalonia, so it would use the viewer's WebGL path directly,
without the `NativeControlHost`; this wasn't tried.

## What it means for the conventions

- **C19** stays open for the owner. The evidence favours A2: C# throughout, both heads proven, B unnecessary.
  *(Since settled as A2, with C17's overlay rule and C18: see [conventions.md](../conventions.md).)*
- **C17**: overlays drawn by the viewer itself, because of airspace in the browser.
- **C18** is supported: CPU picking is quick in both heads; the tree's build in the browser needs care (finding 6).
- **C4**: the browser head needs the `wasm-tools` workload, which continuous integration must install. ANGLE, not
  WGL, on Windows.
- **C6**: the viewer's drawing goes through a small interface with two implementations: OpenGL through Avalonia on the
  desktop, WebGL2 through JavaScript in the browser. The browser one needs `net10.0-browser`, so it lives in the
  browser head or in a browser-targeted part of `Kerf.Swarf.Viewer`.

## Not done

- Candidate B (not needed).
- Firefox and Safari; Linux and macOS desktops; a laptop that draws on one GPU and shows on another.
- Section planes, hidden lines and thick edges: WebGL draws lines one pixel wide, so thick edges will need triangles.
- A frame rate with the browser's interpreter replaced by AOT; VS Code on the integrated GPU.

## Reproducing it

On `spike/b-viewer-drawing`, in `spikes/B/Viewer`:

```
dotnet run --project Spike.SceneGen -c Release -- scenes
dotnet test Spike.Tests -c Release
dotnet build Spike.Viewer.Desktop -c Release
dotnet publish Spike.Viewer.Browser -c Release -o artifacts/browser
powershell -File run-matrix.ps1
```

`run-matrix.ps1` sets Windows' GPU preference for the spike's `.exe` only; `..\prefer-gpu.ps1 <exe> -Remove` clears it.
Interactively: `Spike.Viewer.Desktop.exe --scene big` (drag to orbit about the point under the cursor, right or middle
drag to pan, wheel to zoom towards the cursor), or the browser build with `?scene=big`.
