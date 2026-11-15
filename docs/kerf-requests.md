# Requests for Kerf

*Swarf doesn't change Kerf (CLAUDE.md, C5). When Swarf needs something Kerf lacks, or finds Kerf doing something
wrong, it asks Kerf's owner here: what, why, and a small example. The owner has said he'll make time for requests that
make sense (15 November 2026). Mark a request done, with the Kerf version, rather than deleting it.*

## Open

### 1. Packages that run on every platform

- **What:** ship IL-only assemblies in `lib/net10.0`, and the win-x64 ReadyToRun builds in
  `runtimes/win-x64/lib/net10.0`, so NuGet picks the precompiled one on Windows x64 and the IL everywhere else; or
  publish IL only.
- **Why:** Kerf 0.3.0–0.6.0's assemblies are win-x64 ReadyToRun images (PE machine `Amd64`, flags `ILLibrary`). .NET on
  Linux x64 and macOS arm64 rejects them with `BadImageFormatException` on first use, so Swarf can't run there.
  `pack-nuget.ps1`'s comment that elsewhere ".NET ignores the precompiled code" doesn't hold. Swarf's CI lets its
  Linux and macOS jobs fail until this is fixed.
- **Example:** Swarf's CI (PR #5): on `ubuntu-latest` and `macos-latest`, `new Box(10, 10, 10)` throws
  `System.BadImageFormatException: An attempt was made to load a program with an incorrect format. (0x8007000B)`;
  `windows-latest` passes.
- *Raised 15 November 2026.*

### 2. The bounding-volume code under Mono's WebAssembly AOT compiler

- **What:** make `Kerf.Engine.Geometry.Bvh.RadixSorter<T, TVec>` (and any similar generic maths on the meshing and
  Boolean paths) work under Mono's AOT compiler, for instance with non-generic instantiations for `double` on the hot
  paths, or without shared generics over the vector structs.
- **Why:** AOT is the main lever on the browser's 12–17× slowdown (spike A). Today an AOT build fails at the first
  fillet.
- **Example:** on Swarf's `spike/a-kerf-in-browser` branch, `dotnet publish spikes/A/Spike.Plain -c Release
  -p:RunAOTCompilation=true`, then open it: `RuntimeError: function signature mismatch` in
  `RadixSorter<T, TVec>.Perform`, compiled as shared generic code over value types ("gsharedvt"). A trivial app runs
  under AOT, so the toolchain is sound. Worth reporting to dotnet/runtime too, once there's a small repro.
- *Raised 14 November 2026 (spike A write-up).*

### 3. Kerf's own parallel loops in multithreaded WebAssembly

- **What:** let `OSD_Parallel` use threads when the browser runtime has them, rather than treating every browser as
  threadless.
- **Why:** meshing (36× slower in the browser, the worst ratio in spike A) and BVH building would gain. Lower priority:
  Swarf's own rows already run at once.
- **Example:** `OsdParallel.HasThreads` is `!OperatingSystem.IsBrowser() && !OperatingSystem.IsWasi()`; a check for
  real thread support would serve both browser builds.
- *Raised 14 November 2026 (spike A write-up).*

## Done

*None yet.*
