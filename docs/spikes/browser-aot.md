# Spike: ahead-of-time compilation for the browser build

*19 November 2026. The spike's code and raw results are on the `spike/browser-aot` branch, under `spikes/aot` (not
merged); every number below comes from a file in `spikes/aot/results`, or from that branch's CI run
[44597577255](https://github.com/renegadedynamics/swarf/actions/runs/44597577255).*

## The question

The browser build evaluates models 12 to 17 times slower than the desktop (spike A). It is built interpreted, because
AOT didn't run (spike A: a Mono bug Kerf triggered) and because C2 keeps the browser on the interpreted build until the
owner decides. Kerf fixed its side in 0.7.0 (Swarf's request 2) and measured its own operations 4 to 7 times quicker
under AOT. What would AOT do for Swarf's own browser build, the whole app, in build time, download, start-up,
evaluation speed and correctness, and does anything break?

## The answer in short

- **AOT runs, and gives exactly the interpreted build's results**: every result and every mesh of 68 graphs (the five
  examples, three heavier models, and every file under `tests/files`) is the same to the bit in all four browser builds.
  No trimming or linker warning, in either AOT build.
- **Evaluation is 4.3 times quicker single-threaded and 5.2 times quicker multithreaded.** The gap to the desktop
  narrows from about 20 times to 5 times (single-threaded) and 3.5 times (multithreaded). The bracket example, evaluated
  and meshed, takes 138 ms in the multithreaded AOT build against 767 ms interpreted and 50 ms on the desktop.
- **The download doubles:** 21.2 MB Brotli-compressed against 10.8 MB. On a fast connection start-up is the same
  (about 0.9 s); at 20 Mbit/s a first visit takes about 9.3 s against 5.1 s. A visit with the files cached is the same.
- **The build takes about ten minutes longer on GitHub's runners:** 11.5 minutes to publish each AOT build, against
  1.3 to 2 minutes interpreted.
- **Two faults turned up that aren't AOT's, found in the interpreted builds too**, below: the multithreaded build
  sometimes hangs when the page is loaded again in the same tab, and the fallback to `/basic/` doesn't work.
- **Recommendation:** AOT for what ships (both deployed builds) and for CI's runs on `main`, with pull requests staying
  interpreted and a start-up check on every browser build. It needs the owner's view on C2's licence question first.

## How it was measured

**Machine:** an Apple M1 Pro (10 cores, 16 GB), macOS, .NET SDK 10.0.400 with the `wasm-tools` workload (browser runtime
10.0.15), Kerf.Modeling and Kerf.Sketching 0.8.0, Avalonia 12.1.6, headless Chrome for Testing (Playwright's
chromium-1243), WebGL in software (SwiftShader). The SDK here is Homebrew's; unlike C4's note from the VS Code viewer
work, its builds saw the workload this time (SkiaSharp's native library was linked, and the app drew).

**The builds:** the browser head from `main` (0.2.0) with the spike's workload added (about 15 kB compressed), each of
the four published in Release from its own fresh clone (a clean `obj/`, C4): single-threaded and multithreaded
(`WasmEnableThreads`), each interpreted and with `RunAOTCompilation=true`. Full AOT built and ran, so the middle
settings (profile-guided AOT, AOT for Kerf's assemblies only) weren't needed and weren't tried. Emscripten already
optimises for size (`-Oz`) by default.

**The workload** (`spikes/aot/AotBench.cs`, the same code on the desktop and in the browser): each graph evaluated by
the app's evaluator, `new Evaluator().Evaluate(graph)` inside `Task.Run` as `AppStore` does, a fresh evaluator each run
so nothing comes from its cache; then its last solid meshed as the view meshes it (`SceneItem.FromShape`). Each graph
once cold and five times warm, in two rounds, the desktop and the four builds interleaved. The graphs: the five
examples; three heavier ones (a box filleted on every edge and shelled with its top open; a 150 mm plate with a 14 × 14
grid of holes, a pattern of a pattern cut from it; a constrained sketch of 41 lines, a staircase with every step
dimensioned, extruded); and the 63 graphs under `tests/files`. In the browser the workload runs in the started app
(`?bench=5`), so Avalonia, the view and the runtime are all there. Each top-level node's result is recorded as
`FileCompatibilityTests` records it (kind, volume, area, number, error code, every digit), and the mesh as its triangle
count and a hash of every float and index.

**The desktop:** a console app over the same code (`spikes/aot/Bench.Desktop`), with the desktop head's runtime
settings (TieredPGO off, `CallCountingDelayMs` 0).

**Start-up:** the time from navigation to the app's first drawn frame (`performance.now()` when Avalonia's first
animation frame after the view loads runs), served with Brotli and the web app's headers, five rounds per build: cold
(browser cache cleared), warm (the same page again, files cached), and cold at 20 Mbit/s with a 40 ms round trip
(Chrome's network emulation).

## Results

### The four builds

| Build | Publish, this Mac | Publish, GitHub (ubuntu-latest) | Brotli-compressed | Start-up cold / warm / cold at 20 Mbit/s | Evaluation, all 68 graphs | Against interpreted | Against the desktop |
|---|---|---|---|---|---|---|---|
| Single-threaded, interpreted | 45 s | 1 min 56 s | 10.83 MB | 0.95–1.15 s / 0.89–0.91 s / 5.18–5.23 s | 23.2 s | – | 21.6× slower |
| Multithreaded, interpreted | 54 s | 1 min 16 s | 10.86 MB | 0.79–0.89 s / 0.74–0.88 s / 5.02–5.13 s | 19.8 s | – | 18.5× slower |
| **Single-threaded, AOT** | 5 min 38 s | 11 min 27 s | 21.15 MB | 0.91–1.06 s / 0.88–0.89 s / 9.22–9.54 s | 5.4 s | **4.3× quicker** | **5.0× slower** |
| **Multithreaded, AOT** | 5 min 14 s | 11 min 31 s | 21.23 MB | 0.87–0.90 s / 0.87–0.93 s / 9.21–9.40 s | 3.8 s | **5.2× quicker** | **3.5× slower** |
| Desktop | | | | | 1.1 s | | |

Evaluation is the sum over all 68 graphs of the median warm evaluation plus the median warm mesh. The start-up
ranges leave out each browser's first visit, which took 3.5 to 4.8 s for every build (Chrome itself warming up). The
GitHub times are the `Publish` step alone; a browser job adds about 40 s around it (checkout, the workload).

### Evaluation, graph by graph

Median of 10 warm runs (two rounds of five), evaluation + mesh, in milliseconds:

| Graph | Desktop | Single, interpreted | Multi, interpreted | Single, AOT | Multi, AOT |
|---|---|---|---|---|---|
| Bracket (example) | 24 + 26 | 399 + 476 | 469 + 298 | 83 + 95 | 83 + 55 |
| Sketched link (example) | 12 + 4 | 167 + 92 | 217 + 51 | 48 + 19 | 39 + 11 |
| Constrained link (example) | 1.4 + 0.9 | 28 + 21 | 26 + 12 | 13 + 4.5 | 5.6 + 2.7 |
| Spacer (example) | 6.5 + 1.9 | 112 + 60 | 135 + 30 | 29 + 12 | 22 + 7.1 |
| Hole plate (example) | 18 + 4.8 | 305 + 155 | 344 + 76 | 62 + 32 | 61 + 18 |
| Filleted and shelled box | 32 + 11 | 469 + 415 | 642 + 174 | 85 + 77 | 85 + 31 |
| Plate with 196 holes | 315 + 337 | 6,362 + 9,031 | 5,099 + 7,173 | 1,114 + 2,199 | 771 + 1,724 |
| Sketch of 41 lines, solved and extruded | 9.1 + 3.3 | 113 + 66 | 176 + 38 | 32 + 12 | 26 + 7.5 |

The multithreaded builds mesh about twice as fast as the single-threaded ones (Kerf's parallel loops use up to four
threads there, since 0.7.0). The first evaluation after start-up (the bracket, cold) took 0.65 s + 0.14 s to mesh in
the multithreaded AOT build, against 1.15 s + 0.50 s interpreted and 0.62 s + 0.13 s on the desktop (its JIT
warming up).

### Download

| | Single, interpreted | Single, AOT |
|---|---|---|
| `dotnet.native.wasm` (the runtime, and under AOT every assembly's compiled code) | 2.51 MB | 14.58 MB |
| `Kerf.Kernel.ModelingAlgorithms` | 2.30 MB | 1.61 MB |
| `Kerf.Kernel.ModelingData` | 1.13 MB | 0.93 MB |
| `System.Private.CoreLib` | 0.57 MB | 0.41 MB |
| `Avalonia.Fonts.Inter` | 0.47 MB | 0.47 MB |
| `Kerf.Kernel.Foundation` | 0.47 MB | 0.37 MB |
| Everything, Brotli-compressed | 10.83 MB | 21.15 MB |
| Everything, as files | 34.7 MB | 94.5 MB |

Under AOT the assemblies are still downloaded, smaller (their compiled methods' IL is stripped), for their metadata
and for what still runs in the interpreter. The multithreaded builds are within 0.1 MB of these.

### Correctness

- **The four browser builds agree to the bit**: every node's result and every mesh hash of all 68 graphs is the same
  interpreted and AOT, single-threaded and multithreaded. AOT changes nothing.
- **Against the desktop** (macOS, arm64), the browser differs in the last digit or two of five measures and in the bits
  of eleven meshes, in every browser build alike, so not from AOT:
  - volumes and areas: the plate with 196 holes (volume 111909.29399814956 on the desktop, …54 in the browser);
    `op.draft` (volume …935 / …936, area …445 / …444); `op.pattern-circle` (area …734 / …735); `part.cone` (volume
    2094.3951023931954 / 2094.395102393196); `part.torus` (volume 6316.546816697189 / 6316.546816697186). Each is
    within a few parts in 10¹⁶, well inside `FileCompatibilityTests`' tolerance of a millionth.
  - meshes (the same triangle counts, different bits): the bracket, the sketched link and the spacer (examples and
    their files), the 196 holes, and `op.draft`, `op.fillet`, `op.pattern-circle`, `op.revolve`, `part.cone`,
    `part.cylinder` and `part.torus`: all with curved faces. Spike A found planes and cylinders bit for bit and Kerf's
    WebAssembly study found curved shapes differing in the last bits from the browser's sine and cosine; cylinders now
    differ too.
  - Every kind and every error code is the same (the empty-block and missing-argument errors of the flow and list
    operations' files included).

### What broke, and what didn't

- **Nothing new under AOT.** No trimming, linker or Emscripten warning in either AOT build; both started and ran the
  whole workload; the multithreaded AOT build has its worker files (`dotnet.native.worker*.mjs`), as CI checks; the
  put-together site (`tools/web/site.mjs`, both AOT builds) ran the workload under the web app's Content Security
  Policy, whose `'wasm-unsafe-eval'` is all AOT needs too. The single-threaded AOT build's 20 start-ups were all fine.
- **The multithreaded build sometimes hangs when loaded again in the same tab**, interpreted and AOT alike: in one of
  four rounds for each (and once in an earlier run), the warm visit never drew a frame, printed nothing, and the tab
  stopped answering Chrome's debugging protocol. The single-threaded builds never did (48 visits). It may be headless
  Chrome tearing down a page with live worker threads; whether a person reloading the web app meets it isn't known.
- **The fallback to `/basic/` doesn't work**, interpreted and AOT alike. Served without COOP and COEP, the root page
  throws "SharedArrayBuffer is not enabled on this page" and stays on its splash; it never reaches `/basic/`.
  `main.js` checks `crossOriginIsolated` before loading .NET, but it imports `dotnet.js` statically, and the
  multithreaded `dotnet.js` asserts at the top of the module, before `main.js`'s own code runs. Importing it
  dynamically, after the check, should mend it. This is a fault in what ships today (`release/0.1`'s `main.js` imports it the
  same way), separate from AOT.
- **"Failed to patch opcode … into a monitor point"** appears on the console of both multithreaded builds while they
  work, AOT included (the interpreter still runs what AOT didn't compile). Kerf saw the same (its decision 2477);
  results are unaffected.

## The licence (C2)

Under AOT, Kerf's code is compiled into `dotnet.native.wasm` with everything else, so a changed Kerf can't be dropped
into a built site on its own. Spike A found that even the interpreted, trimmed build doesn't allow that in practice (a
replacement has to be trimmed with the app). Swarf being open source, anyone can rebuild either build with a changed
Kerf, and the README says how. Whether that satisfies LGPL 2.1's relinking condition for an AOT build is the owner's
question, as C2 says; nothing here changes the facts spike A gave.

## Recommendation

**Turn AOT on for what ships**, both deployed builds (the web app's multithreaded build and `/basic/`), once the owner
is content on C2. It is the largest lever on the browser's speed that exists today: four to five times quicker at
everything Kerf does, results unchanged to the bit, nothing new broken. The cost:

- **Download: about 10.4 MB more** for a first visit and after each release (the fingerprinted files change), nothing
  for a visit with the files cached. About 4 s more at 20 Mbit/s; nothing noticeable on a fast connection.
- **CI: about 10 minutes more per AOT build** on GitHub's runners. Pull requests stay interpreted (as now, about 2.5
  minutes a browser job); pushes to `main` and release branches, the weekly run and the deploys build AOT (about 12
  minutes a job). The repository is public, so the minutes cost nothing, but they are wall time: a deploy builds its
  two AOT builds in parallel jobs (about 13 minutes) rather than one after the other (about 24).
- **Something must still test what ships:** every browser build in CI, interpreted or AOT, opens in headless Chrome
  and evaluates an example (a guide scene) before it counts as built, so an AOT build that fails at start-up fails CI.
- **Stays interpreted:** the VS Code viewer (it never models, and its download matters more than its speed) and the
  guide's screenshots (they show the app, not its speed).

**Separately**, the fallback to `/basic/` wants mending (a fix on `release/0.1`, which has it too), and the multithreaded
build's hang on reload wants a look in a real browser.

## Not measured

- Firefox and Safari; a real (not emulated) slow connection; a phone.
- Whether the hang on reload happens to a person in a headed browser.
- The middle settings (profile-guided or partial AOT): full AOT worked, so they weren't needed. A partial AOT that
  compiled only Kerf's assemblies might save some of the 10 MB at some cost in speed.
- Memory use under AOT.
- Windows and Linux build machines (GitHub's Linux runner was measured for build time only).

## Reproducing it

On `spike/browser-aot`, in `spikes/aot`:

```
bash build.sh <name> <threads true|false> <aot true|false>     # a fresh clone, published, timed and sized
dotnet run -c Release --project Bench.Desktop -- ../../tests/files 5
node run.mjs bench   <wwwroot> <out.txt> 5                     # the workload in headless Chrome
node run.mjs startup <wwwroot> <out.txt> 5                     # start-up, cold, warm and at 20 Mbit/s
node run.mjs site    <site>    <out.txt>                       # a put-together site served without isolation
python3 compare.py desktop.txt name=run.txt ...                # the tables, and every difference from the desktop
```

`CHROME` names Chrome. The branch's CI builds all four on GitHub's runners and times them.
