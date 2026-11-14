# Spike A: Kerf in the browser

*Written 14 November 2026. The spike's code and raw results are on the `spike/a-kerf-in-browser` branch, under
`spikes/A` (not merged); every number below comes from a file in `spikes/A/results`.*

## The question

Can Kerf do real work inside an Avalonia browser app, and at what cost? In particular: does it run at all; do
independent rows gain from running at once (C12); how fast is it, cold and warm, interpreted and AOT; how big is the
download; what does trimming break; what of the licence (C2); and can the work run off the UI's thread?

## The answer in short

- **Kerf works in the browser, correctly.** Every check passed in every build that started: the same volumes as the
  desktop to the last digit, the same meshes bit for bit, warnings kept per row. Trimming gave **no warnings** from
  Kerf.Modeling or Schematiq.Collections.
- **It is 12–17× slower than the desktop** (interpreted WebAssembly): the roadmap's chain (box, fillet, cut, mesh)
  takes 284 ms warm against 16.5 ms. A typical maker's operation is tens to hundreds of milliseconds.
- **The download is 8.8 MB compressed** (trimmed, interpreted), Kerf's share 8.3 MB of 28 MB before compression.
- **Multithreaded WebAssembly works with Avalonia 12**, and it answers C12: work in `Task.Run` leaves the page
  responsive (longest gap between frames 23 ms while Kerf worked for 4.7 s), independent rows run at once (1.5–1.9×
  for two), and Kerf's cancellation stops a running Boolean in under 2 ms. On one thread the page freezes for as long
  as Kerf works (up to 4 s here), rows can't overlap, and cancellation can't happen.
- **But the multithreaded build needs cross-origin isolation**, which a VS Code webview doesn't give: there it refuses
  to start. So Swarf's browser head needs two builds, and the evaluator must also work on one thread (C6 already says
  its scheduling is pluggable).
- **AOT doesn't work today:** Kerf's generic-maths bounding-volume code crashes under Mono's AOT compiler ("function
  signature mismatch"). It's a runtime bug Kerf triggers; a request for Kerf is below. AOT would also merge Kerf into
  one binary (C2).
- **Kerf has moved on since the conventions were written:** meshing a shared shape is safe from any thread (C12's
  caveat is obsolete), and `Cancellation.Use` cancels operations that take no token (C12's other caveat too).

## How it was measured

**Machine:** as spike B (Windows 11 Pro, 24 logical processors, RTX 5060 Ti; CPU-bound work here). .NET SDK 10.0.400
with the `wasm-tools` workload (the browser runtime is .NET 10.0.15, the desktop's 10.0.11), Avalonia 12.1.6,
Kerf.Modeling 0.6.0, Schematiq.Collections 1.0.0-beta.1, Chrome 157 in a real window.

**The workload** (`Spike.Workload`, the same code on every head; each result checked by number):

1. **The chain:** `Box(10, 10, 10)`, fillet every edge by 1, cut a cylinder of radius 3, mesh. Its volume must be
   692.8437 mm³ (worked by hand). Cold (the first run), then the median of 10 warm runs.
2. **Two Booleans** (plates with 64 holes), as two independent rows: one after the other, then at once in `Task.Run`;
   medians of 5. The volumes must be right and the same both ways.
3. **One shape meshed from 4 tasks at once**, against the serial mesh, bit for bit (a fingerprint of every float).
4. **Per-row warnings:** a text with a missing font (one warning) beside fillets (none), at once, each in its own
   `Warnings.Capture()`.
5. **Cancellation:** a plate built inside `Cancellation.Use(token)`, the token cancelled 30% of the way through.
6. **Background:** three plates in `Task.Run`, while the page measures its longest gap between frames.
7. **Schematiq.Collections:** a list of 100,000 built by `Push` and read back; a dictionary built and read.

**Heads:** a console app on the desktop; an Avalonia browser app that shows the report and records the longest gap
between Avalonia's animation frames during each test; and a plain WebAssembly app with no Avalonia, to tell Kerf's
behaviour from Avalonia's.

## Results

### Correctness

Every build that started gave volume 692.8437 mm³ and 3,060 triangles for the chain, and the plate's mesh had the same
fingerprint (`9844AA7ADC691F11`, 16,396 triangles) on the desktop and in every browser build: **bit for bit the
same**. (Kerf's own WebAssembly study found tori and spheres can differ in the last bits, from the browser's sine and
cosine; these shapes have planes and cylinders.)

### Speed

| | Desktop | Browser, one thread | Browser, multithreaded |
|---|---|---|---|
| Chain, cold | 171 ms | 713 ms | 754 ms |
| Chain, warm (fillet / cut / mesh) | 16.5 ms (4.6 / 7.6 / 4.3) | 284 ms (59 / 70 / 153) | 317 ms (71 / 80 / 165) |
| Two Booleans, one after the other | 148 ms | 1,799 ms | 1,973 ms |
| Two Booleans at once | 114 ms (1.30×) | 1,820 ms (no gain) | 1,295 ms (1.52×; 1.89× in another run) |
| Schematiq.Collections (list built / read / dictionary) | 17 / 5 / 34 ms | 25 / 13 / 53 ms | 24 / 16 / 55 ms |

The desktop figures are with the default (workstation) garbage collector. Meshing suffers most in the browser (36×);
fillets and Booleans 9–13×. The plain head without Avalonia ran at the same speed as the Avalonia head (chain 291 ms
warm). Untrimmed was 14% slower than trimmed.

### Running rows at once, and the page staying responsive

| | Desktop | Browser, one thread | Browser, multithreaded |
|---|---|---|---|
| Threads | yes | **no** (`PlatformNotSupportedException`) | yes (24 processors visible) |
| Three plates in `Task.Run`: time; longest gap between frames | – | 2.8 s; **2.8 s** (ran on the UI's thread) | 4.7 s; **23 ms** |
| Cancellation of a running Boolean | stops 1–2 ms after the token | **impossible**: the token's timer never runs while Kerf does | stops 1.5 ms after the token |
| Warnings per row, at once | kept apart | kept apart | kept apart |

Two oddities on the multithreaded build, recorded but not explained: work on a pool thread ran about 1.7× slower than
the same work on the main thread (4.7 s for three plates against 2.8 s single-threaded; single operations on the main
thread cost the same in both builds), and the gain from two at once varied between runs (1.43–1.89×). Kerf's own
parallel loops (meshing, BVH building) run serially in any browser, multithreaded or not: Kerf decides it has threads
with `!OperatingSystem.IsBrowser()` (`OsdParallel.cs`), so only Swarf's own tasks run at once.

### The desktop: garbage collector and runtime settings

Two Booleans, one after the other and at once:

| Setting | One after the other | At once | Gain |
|---|---|---|---|
| Workstation collector (default) | 148 ms | 114 ms | 1.30× |
| Server collector | 109 ms | 65 ms | 1.67× |
| Workstation, TieredPGO off and CallCountingDelayMs 0 | 101 ms | 74 ms | 1.38× |
| **Server, TieredPGO off and CallCountingDelayMs 0** | **82 ms** | **47 ms** | **1.76×** |

This is what Kerf's guide (section 9) recommends for a host that runs many operations, with its caveat: on a machine
other busy processes share, the server collector's pauses grew to seconds. Single runs, so read the trend, not the
digits.

### Download size

| Build | Brotli-compressed | As files | Kerf's assemblies | Runtime (`dotnet.native.wasm`) |
|---|---|---|---|---|
| Interpreted, trimmed, one thread | **8.8 MB** | 28.0 MB | 8.3 MB | 8.5 MB |
| Interpreted, trimmed, multithreaded | 8.8 MB | 28.1 MB | 8.3 MB | 8.6 MB |
| Interpreted, untrimmed | 30.5 MB | 92.1 MB | 51.6 MB | 9.3 MB |
| AOT, trimmed (doesn't run, below) | 15.4 MB | 67.5 MB | 8.3 MB (metadata) | 48.0 MB (Kerf's code compiled in) |

Trimming removed Kerf.Kernel.DataExchange entirely (nothing in the workload reads or writes STEP); an app that exports
STEP will be bigger. Memory at the end of a run: a 23–29 MB managed heap in the browser; 175 MB working set on the
desktop.

### Things that went wrong on the way (and matter for continuous integration)

- **Switching `WasmEnableThreads` over a previous build's `obj/` gave a runtime that failed at start-up**
  (`mono_wasm_start_deputy_thread_async() failed`, `RuntimeError: unreachable`). Built clean, it started every time.
  Each browser variant must be built in its own clean folder.
- **The multithreaded build without cross-origin isolation stops at start-up** with "SharedArrayBuffer is not enabled
  on this page" (COOP and COEP headers missing). A server must send both headers; a VS Code webview can't.

## AOT

Both AOT builds (one thread and multithreaded) failed at start-up with `RuntimeError: function signature mismatch`,
and so did the plain head without Avalonia. A trivial app built the same way ran, so the toolchain is sound. With
native symbols kept, the stack names Kerf: `Kerf.Engine.Geometry.Bvh.RadixSorter<T, TVec>.Perform`, compiled as
shared generic code over value types (Mono's "gsharedvt"), calling into the interpreter and back through a wrapper
whose signature (nested `ValueTuple`s of `double`) doesn't match. `RadixSorter<T, TVec>` is generic maths:
`T : unmanaged, INumber<T>, IMinMaxValue<T>`, `TVec : unmanaged, INCollection_Vec<T, TVec>`. This is a bug in Mono's
AOT compiler that Kerf's code triggers; it fails at the first fillet. So AOT's speed wasn't measured.

## The licence (C2): facts for the owner

- **In the interpreted build each of Kerf's assemblies is its own file** (`Kerf.Kernel.Foundation.<hash>.wasm` and so
  on, the "Webcil" format). The runtime loads them by name from a manifest inside `dotnet.<hash>.js`, which records
  a SHA-256 hash for each; `index.html` in turn records the hash of `dotnet.js`.
- **Swapping a file without updating the hashes fails loudly** (the download is refused).
- **Swapping it and updating both hashes loads the new file**, but in a trimmed build it then failed: the replacement
  (an untrimmed build of the same assembly) referenced `System.Runtime`, which the trimmer had removed from the app.
  Trimming processes the whole app together, so a replacement Kerf assembly has to be trimmed with the app, not
  dropped in. An untrimmed build (30.5 MB compressed) keeps the framework's forwarding assemblies.
- **Under AOT, Kerf's code is compiled into `dotnet.native.wasm`** with everything else (48 MB), so it can't be
  replaced on its own at all.
- Swarf being open source, anyone can rebuild the whole app with a changed Kerf from source, whatever the build. Whether
  that satisfies LGPL 2.1's relinking condition for each kind of build is a question for the owner (and possibly a
  lawyer), not for this spike.

## Running Kerf in a web worker

Not built. Multithreaded WebAssembly already keeps the page responsive where it can run. Where it can't (a VS Code
webview), a second .NET runtime in a web worker would be the way to keep a long operation off the UI, but then the
app could hold no Kerf shapes, only ids and meshes passed as messages, which would change C6 and C15 deeply. With
typical operations taking tens to hundreds of milliseconds, a single-threaded VS Code viewer that freezes during a long
Boolean seems the better trade for now; revisit if it isn't.

## Requests for Kerf (for the owner)

1. **Mono AOT crashes in the BVH's generic maths.** *What:* make `Kerf.Engine.Geometry.Bvh.RadixSorter<T, TVec>` (and
   any similar generic-maths code on the meshing and Boolean paths) work under Mono's WebAssembly AOT compiler, for
   instance by giving the hot paths non-generic instantiations for `double`, or by avoiding shared generics over the
   vector structs. *Why:* AOT is the main lever on the browser's 12–17× slowdown. *Example:*
   `dotnet publish spikes/A/Spike.Plain -c Release -p:RunAOTCompilation=true` on the spike branch, then open it: the
   first `Fillet` fails with `RuntimeError: function signature mismatch` in `RadixSorter<T, TVec>.Perform`. Worth
   reporting to dotnet/runtime too, once there's a small repro.
2. **Kerf's own parallel loops in multithreaded WebAssembly.** *What:* let `OSD_Parallel` use threads when the
   browser runtime has them, rather than treating every browser as threadless. *Why:* meshing (36× slower in the
   browser, the worst ratio) and BVH building would gain. *Example:* `OsdParallel.HasThreads` is
   `!OperatingSystem.IsBrowser() && !OperatingSystem.IsWasi()`; a check for real thread support (for instance, whether
   starting a thread is supported) would serve both builds. Lower priority: Swarf's own rows already run at once.

## What it means for the conventions

- **C2:** the facts above, for the owner's decision. Keep to the interpreted build until then (AOT doesn't run anyway).
- **C4:** two browser builds (multithreaded for the web app, single-threaded for VS Code), each built clean; the web
  app must be served with COOP and COEP. On the desktop, Kerf's recommended runtime settings (TieredPGO off,
  CallCountingDelayMs 0), and the server collector where the machine is the app's own.
- **C6:** confirmed that Core's scheduling must be pluggable: real threads in the multithreaded browser build and on
  the desktop, one thread in VS Code.
- **C12:** both caveats are obsolete: meshing a shared shape is safe from any thread (bit for bit), and
  `Cancellation.Use` cancels any Kerf operation on its flow, stopping a Boolean within 2 ms. On one thread, though,
  nothing can cancel a running operation, and the page freezes while it runs.
- **C15:** checked: Schematiq.Collections trims without warnings and works under WebAssembly, at about half its
  desktop speed.

## Not done

- AOT's speed (it doesn't run); the web worker approach; Firefox and Safari.
- Why work on a pool thread ran slower in the multithreaded build.
- Repeated runs for confidence intervals (the medians are of 5 or 10, the variants run once).

## Reproducing it

On `spike/a-kerf-in-browser`, in `spikes/A`:

```
powershell -File run-desktop.ps1          # the desktop under each garbage collector
powershell -File run-variants.ps1         # each browser variant built clean, sized, and run in Chrome
powershell -File build-aot-diagnosis.ps1  # the trivial AOT app, and the workload under AOT with symbols
```

`run-browser.ps1 -Root artifacts/<variant>/wwwroot -Report results/x.txt` runs one build; `SWARF_NO_ISOLATION=1`
makes the test server leave out COOP and COEP.
