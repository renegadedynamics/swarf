# Plan: Swarf 0.1.0

*Written 16 November 2026, at the owner's request: "make a plan for an initial v0.1.0 release of Swarf. We'll want this
to include a Windows installer and the multi-threaded web app." A plan for the owner to approve; the questions are at
the end. Kerf 0.8.0 and Kerf.Sketching 0.8.0 are taken (#58).*

## What 0.1.0 is

- **The desktop app for Windows, as an installer**, and for macOS (the MacBook's part, below), from a GitHub release
  tagged `v0.1.0`, with the `swarf` command line beside it.
- **The web app**, multithreaded, invite-only, on Azure Static Web Apps (web-app.md), deployed from the same tag.
- **The command line** for Windows, macOS and Linux, as releases already attach it.
- Release notes (a `CHANGELOG.md`, started with 0.1.0), and the README saying how to install.

## The work, in order

### 1. What's in the app

Kerf 0.8.0 unblocks what was waiting for it.

**Constrained sketches, #37 to #41, are in 0.1.0 (owner, 16 November 2026),** to take advantage of Kerf.Sketching
0.8.0. The five are stacked (each based on the one before), so, one at a time from #37:

1. Bring the branch up to date with `main` (#37 merges `main` in; each later one merges the one before it), resolving
   conflicts with what has landed since (operations, the chat panel, scoped names, Kerf 0.8.0's packages).
2. Remove its `nuget.config` (the local folder for the 0.1.0 previews), and take `Kerf.Sketching` 0.8.0 from the
   central versions (#58) in place of the preview.
3. Use what 0.8.0 adds, where that part of the work needs it: in part 1 (the row), degrees of freedom and
   `sketching.conflicting`, `.redundant`, `.flipped` and `.ambiguous` shown on the row, by name, as the requirements
   asked; in part 2 (seeing it), `FreeEntities` to colour free geometry; in part 4 (dragging),
   `SketchSolveOptions.Drag`, with `Diagnose = false` on the cheapest frames, re-solving from the last frame's
   `solution.Sketch` (Kerf's sketching/docs/dragging.md, "What Swarf should call when"). The previews' workarounds go
   (moving the drawn point with `WithPoint` and solving again, Swarf's own guesses at what's free).
4. Run every test and the headless screenshots, take it out of draft, retarget it to `main` before the one below it
   merges (a stacked pull request closes when its base branch is deleted), and merge.

Part 6 of the sketch plan (constrained-sketches.md), the browser timings, follows, with the multithreaded build once
step 2 is done.

**Proposed besides (the owner decides):**

- **Sketch mode's rough edges:** placing dimension labels by hand, a tangent arc from a line's end, selecting a line's
  end points, faces lagging during a drag, sketch notes drawn sharply.
- **Holes** from a constrained sketch's points (Kerf's `MakeHole`, counterbore, countersink).

Then a feature freeze: from here only fixes go into 0.1.0.

### 2. The multithreaded viewer (the web app's blocker)

docs/handover.md has the problem and the directions: the view is blank in the multithreaded build because its frame
loop calls C# synchronously from the browser's main thread. Make C# drive the frames (and drain pointer events once a
frame), keeping the single-threaded build working. Done when the bracket example draws, orbits, picks and drags in
the multithreaded build, locally and on a pull request's preview.

### 3. The web app's step 2 (web-app.md)

Sign-in on every route for the `beta` role; the single-threaded build as the fallback where the page can't be
isolated, with a banner; autosave to the browser's storage, and a warning before closing with unsaved changes; Open,
Save and Export in Firefox and Safari; the Content Security Policy; licence and privacy pages; a message where WebGL 2
is missing. The chat panel stays desktop-only (decided).

### 3a. The user guide, help in the app, tutorials and examples (owner, 16 November 2026)

A complete guide as HTML with screenshots, the operation's documentation shown in the palette and the inspector,
tutorials and example sheets, and a guide to Swarf with Claude Code: [user-guide.md](user-guide.md) has the plan.
Its first two steps (the screenshot tool and site skeleton; help in the app) run beside the viewer and packaging; the
tutorials follow the feature freeze, so their pictures show what ships.

### 4. Packaging, shared by both platforms (do first, on Windows; then the MacBook can start)

**Proposed: Velopack** (MIT licence; `vpk`, a .NET tool) for both installers: on Windows a `Setup.exe` that installs
per user with no administrator prompt; on macOS an `.app` bundle in a signed, notarised `.pkg`; Linux later if wanted
(an AppImage). It also gives **updates** from the GitHub releases (checked at start, applied on the next restart, the
maker asked first), and runs Velopack's hooks at install and uninstall, where Swarf registers and removes the `.swarf`
file type (today a palette command). Alternatives considered: Inno Setup or WiX (Windows only, two tools to keep), MSIX
(needs signing even to try, and the Store's rules).

The shared part, one pull request:

- `VelopackApp.Build().Run()` first thing in the desktop's `Main`, with the install and uninstall hooks.
- The version from the tag (`v0.1.0` → `0.1.0`) stamped into the build, and shown in an About item in the palette.
- **The command line in the install:** today `cli/` is a second copy of Kerf and much else (98 MB of the 395 MB
  publish). Publish it per platform beside the app, ReadyToRun, and have the app's "Add Swarf to Claude Desktop" and
  "Use Swarf in Claude Code" commands point at it there; measure, and share files where it's safe.
- Trim the publish: no `.pdb` files (100 MB of SkiaSharp's and HarfBuzz's symbols), and the Anthropic SDK only once.
- `packaging/` for each platform's files; a `release.yml` with one job per platform, so Windows and macOS work in
  separate files and jobs.

### 5. The Windows installer

`dotnet publish src/Kerf.Swarf.Desktop -c Release -r win-x64 --self-contained` (ReadyToRun, from #58), then
`vpk pack`, in a `windows` job of `release.yml`. Start menu entry, the `.swarf` file type and its icon, uninstall from
Settings. Win-arm64 too if the owner wants it (the command line already ships it). **Build the guide first**
(`cd site && npm ci && npm run build`): the desktop build carries `site/dist` as `guide/` when it's there, for F1 and
the help button, offline; without it the app falls back to the published guide. The same goes for the macOS job.

- **Signing:** an unsigned installer works, but Windows SmartScreen warns "Windows protected your PC" until enough
  people have run it. Options for the owner, below; Velopack signs with whichever is chosen.
- Tested on a clean Windows (a VM or Windows Sandbox): install, open a `.swarf` by double-click, update from a
  `0.1.0-beta.1` to a `0.1.0-beta.2`, uninstall leaving nothing behind but the maker's files.

### 6. The macOS installer (the MacBook)

`dotnet publish -r osx-arm64` (and `osx-x64` if wanted), an `.app` bundle (Info.plist with the bundle id, the
`.swarf` document type, an `.icns` made from assets/logo/swarf-1024.png), signed with a Developer ID and notarised by
`vpk pack` (codesign and notarytool), in a `macos` job of `release.yml` on a macOS runner. Tested on a Mac that has
never run Swarf: Gatekeeper opens it without a warning, Cmd shortcuts, the Keychain for the chat panel's key, opening
a `.swarf` from Finder.

### 7. Release

- `CHANGELOG.md`; the README's install section (Windows, macOS, the web app's invitation, the command line).
- **One tag for everything:** `v0.1.0` builds and attaches the installers and the command line, and deploys the web
  app (today the web app deploys on `web-v*`; proposed: the same tag, so a release is one thing).
- Before tagging: CI on every platform (run by hand: macOS is weekly), the browser screenshots, a pass through the
  examples on each platform, and a `v0.1.0-rc.1` tag first to try the whole pipeline (Velopack treats it as a
  prerelease channel).

## When the MacBook can start

**After step 4's shared pull request is merged** (and #58, Kerf 0.8.0 with ReadyToRun). Before that, the Mac and
Windows work would both change the desktop's `Main`, its project file and `release.yml`, and decide the packaging
twice. If the owner wants the MacBook busy sooner, the safe part to start now is the bundle itself: the `.icns`, the
Info.plist with the `.swarf` document type, and checking `dotnet publish -r osx-arm64` runs from Finder as an `.app`,
in files under `packaging/macos/` that nothing else touches.

For the MacBook's agent, once it starts: read this plan and docs/handover.md; work in `packaging/macos/` and the
`macos` job of `release.yml`; the bundle id and signing identity are the owner's (below); test with
`tools/desktop/capture.swift`.

## Questions for the owner

1. **Scope:** constrained sketches are in (decided). Sketch mode's rough edges and holes too, or in 0.2.0?
2. **Velopack**, with updates from GitHub releases?
3. **Windows signing:** Azure's own signing service (Artifact Signing, formerly Trusted Signing) was reported in 2026
   to have paused onboarding for individuals and to take only organisations in the US and Canada, so it may not be
   open to you. Options: **SignPath Foundation** (free code signing for open-source projects, after an application), a
   cloud certificate from a certificate authority (Certum's open-source certificate is the cheapest, SSL.com's eSigner
   another), or **unsigned for 0.1.0**, with the README saying how to get past SmartScreen.
4. **macOS signing:** an Apple Developer Program membership ($99 a year) for a Developer ID and notarisation. Without
   one, macOS refuses to open the app until the maker overrides it in System Settings. Do you have one, and as yourself
   or as Renegade Dynamics? And the bundle id (proposed `uk.co.renegadedynamics.swarf`).
5. **Platforms:** Windows x64 and macOS Apple silicon; also Windows on Arm, Intel Macs, Linux?
6. **One tag** for the desktop, the command line and the web app?
