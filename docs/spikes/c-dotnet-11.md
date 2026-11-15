# Spike C: Swarf on .NET 11

*15 November 2026, branch `spike/dotnet11` (not merged). For roadmap step 10's planned move to .NET 11, tried ahead of
Kerf 0.7.0 with Kerf 0.6.0's .NET 10 assemblies.*

## What was tried

- `net11.0` in `Directory.Build.props`, `net11.0-browser` for the browser head and `Kerf.Swarf.Viewer.Web`, and
  `global.json` pinned to SDK 11.0.100. That SDK and its WebAssembly packs were already on the machine.
- Built everything, and ran every test.

## What happened

- **Desktop, Core, Scene, Viewer and App: all fine.** Everything builds with warnings as errors, and all 263 tests pass
  on .NET 11, including the headless UI tests and screenshots. Kerf 0.6.0's .NET 10 assemblies run on .NET 11 as they
  are.
- **The browser head doesn't link.** .NET 11's WebAssembly build uses Emscripten 6.0.2 with native WebAssembly
  exceptions. The native libraries Avalonia draws with, SkiaSharp 3.119.4 and HarfBuzzSharp 8.3.1.3 (which Avalonia
  12.1.6, the latest, depends on), are only built with Emscripten 3.1.56. They use the old setjmp support, so the link
  fails on `saveSetjmp` and `testSetjmp`.
- **SkiaSharp 4 can't stand in.** SkiaSharp 4.157's release candidate does ship Emscripten 6.0.2 builds. But swapping
  in just its native libraries under Avalonia's managed SkiaSharp 3 fails as well: SkiaSharp 3 calls functions SkiaSharp
  4's native library no longer has (`sk_compatpaint_new`, `sk_font_new` and many more). Avalonia itself has to move to
  SkiaSharp 4. No Avalonia release or preview on nuget.org does yet.

## What it means for the move

- **The desktop can move as soon as Kerf 0.7.0 ships.** Nothing in Swarf's own code needed changing.
- **The browser can't move until Avalonia supports .NET 11's WebAssembly toolchain,** most likely with SkiaSharp 4.
  Until then there are two choices, for the owner:
  1. **Wait,** and move everything together when Avalonia is ready. That's simplest, and keeps one target.
  2. **Move the desktop now.** Swarf's libraries would target both `net10.0` and `net11.0`, with the browser head
     staying on `net10.0-browser`, as Kerf's "optional" .NET 11 suggests it allows. This gets .NET 11 on the desktop
     sooner, at the cost of building and testing two targets until the browser catches up.
- **Watch for:** an Avalonia release depending on SkiaSharp 4 (or SkiaSharp 3 builds for Emscripten 6). Then repeat this
  spike's browser step, spike A's timings, and the AOT build (Kerf request 2).
