# Plan: Swarf 0.1.0

*First written 16 November 2026, at the owner's request; rewritten the same evening with the owner's decisions and what
has been done since. Kerf request 11 (thickening past a centre) is left for now (owner).*

## What 0.1.0 is

- **The desktop app** for Windows x64 and Apple silicon, as installers (Velopack), updating itself from GitHub releases,
  with the guide and the `swarf` command line inside.
- **The web app**, multithreaded, invite-only, on Azure Static Web Apps.
- **The guide** on GitHub Pages, matching the release.
- **One tag,** `v0.1.0`, builds and publishes all of it.

## Decided (owner, 16 November 2026)

1. **Sketch mode's rough edges and holes are in 0.1.0**, with the constrained sketches (merged, #37 to #41).
2. **Velopack** for both installers, updates from GitHub releases.
3. **Windows unsigned** for 0.1: SmartScreen warns on first run, and the guide says how to get past it.
4. **macOS signed and notarised:** the owner has an Apple Developer membership. Bundle id `uk.co.renegadedynamics.swarf`.
   Release candidates may go out unsigned until the certificates are ready (owner, 17 November 2026; may be reversed):
   only a tag without a hyphen must be signed.
5. **Windows x64 and Apple silicon only** for 0.1, for the installers. The command line keeps `linux-x64` too (for
   Claude Code on Linux) and drops `win-arm64`. *From 0.2, Linux x64 and Intel Macs too:* see
   [the platforms](#the-platforms-from-020).
6. **One tag for everything:** the installers, the command line, the web app and the guide.
7. **Every "should" and "could"** from the review of 16 November is in (listed under track B), except Kerf request 11.

## Done

- Kerf 0.8.0 and Kerf.Sketching 0.8.0; ReadyToRun for platform publishes (#58).
- Constrained sketches, parts 1 to 5 (#37 to #41).
- The user guide, in full: the site, generated reference, pictures, help in the app, the welcome, every page (#62 to
  #74); a cut that leaves nothing is an error (#72); CI green on every platform (#52, #53, #61, #75).
- Azure: the Static Web App `swarf`, its token, the owner invited (web-app.md). GitHub Pages on.
- Overnight, 16 to 17 November: A1 and A2, the shared packaging and the Windows installer (#77; a manual release run
  built every job; not yet tried on a clean Windows); B1 to B9 (#78 to #85); B11, holes (#87, open: merge after #86);
  B10, sketch mode's rough edges (#86, open); C1, the multithreaded viewer (#88, open, checked on its Azure preview);
  C2 and C3 (#89, open, stacked on #88; its preview is behind the sign-in).
- 17 November, on the MacBook: the first run on macOS. Cmd and Option in the labels (#57); the 3D view, blank on a Mac
  until Avalonia rendered with OpenGL and the shaders were converted for desktop OpenGL (#91). A3, the macOS installer,
  built and tried unsigned (`packaging/macos`, the `macos` job): Swarf.app opens a `.swarf` from Finder, at start-up
  and while running. **Waiting on the owner:** the Developer ID Application and Developer ID Installer certificates
  and the notarisation secrets (A3's pull request names them); then a signed run, and a try on a Mac that hasn't run
  Swarf: install, double-click a sheet, update from one rc to the next.
- 17 November, later: the first release candidates.
  - Release candidates may build the macOS installer unsigned (#93), and production can be deployed from main by hand
    (#94). The guide check takes its screenshots four at a time, about 8 minutes down to 4 (#95).
  - **`v0.1.0-rc.1` failed twice.** First, the workflow's `VERSION` became every project's MSBuild `Version`, and
    `v0.1.0-rc.1` isn't valid, so the guide's restore failed (#96). Then the release was published before its files
    were uploaded, and the repository's immutable releases refused them (#97: a draft, filled, then published). rc.1
    is a published, empty and locked release; its tag can't be reused. The owner has since turned immutable releases
    off.
  - **`v0.1.0-rc.2`** is the first complete release: both installers, the command line for three platforms, the skill
    and the update files. The web app deployed to production on the same tag.
  - **The guide is on GitHub Pages** at last: the `github-pages` environment allowed only `main`, and the owner added
    `v*` tags.
  - The workflows' actions moved to Node.js 24, and the site builds on Node.js 26 (#98).
  - CI now runs every platform and both browser builds on every pull request and merge, as the repository is public.
    `CHANGELOG.md` and the README's install section are written.

## The platforms, from 0.2.0

*Decided 20 November 2026 (the packaging/linux-and-intel-mac pull request), replacing decision 5's "for now".* A
release's desktop packages, each made with Velopack 1.2.161 and each updating from its own feed in the same GitHub
release:

| Package | Files | Velopack channel and feed | Built on |
|---|---|---|---|
| Windows x64 | `Swarf-win-Setup.exe`, `Swarf-win-Portable.zip` | `win` (default): `releases.win.json` | `windows-latest` |
| Apple silicon | `Swarf-osx-Setup.pkg`, `Swarf-osx-Portable.zip` | `osx` (default): `releases.osx.json` | `macos-latest` |
| Intel Mac | `Swarf-osx-x64-Setup.pkg`, `Swarf-osx-x64-Portable.zip` | `osx-x64`: `releases.osx-x64.json` | `macos-latest`, cross-published |
| Linux x64 | `Swarf.AppImage` | `linux` (default): `releases.linux.json` | `ubuntu-latest` |

with each feed's `.nupkg`, `RELEASES*` and `assets.*.json`, and the `swarf` command line for `win-x64`, `osx-arm64`,
`osx-x64` and `linux-x64`. The `attach` job refuses two files of one name, rather than let one overwrite another.

- **Why these channels.** Two Mac packages on one channel would share file names and a feed, and one would replace the
  other's. Apple silicon keeps the default channel and 0.1's names, because copies of 0.1 already installed read
  `releases.osx.json`; Intel has a channel of its own. The app names no channel: Velopack's `UpdateManager` takes the
  channel the package was packed with from the install's manifest (`sq.version`) when none is given (1.2.161's
  `UpdateManager.DefaultChannel` and its locators; checked by packing both and reading their manifests). So
  `Updates.cs` is unchanged.
- **The Intel build is cross-published on the Apple-silicon runner,** and two of its programs are run there under
  Rosetta 2, which `pack.sh` and the workflow require rather than skip: its command line (`swarf ops box`, in the
  publish and in the package), and the packed app itself, in the weaker Mac start-up check below. Not GitHub's
  Intel runners: GitHub has said Intel macOS ends with the macOS 15 image in autumn 2027, and `macos-26-intel` has no
  date of its own; Rosetta has an end too (Apple: through macOS 27), but only the checks lean on it, and they fail,
  saying so, when it goes. Signing and notarisation are the same steps and secrets for both.
- **Neither Mac installer refuses the other kind of Mac:** Velopack writes the installer's `hostArchitectures` from its
  universal updater as `x86_64,arm64`, and has no option to narrow it. macOS refuses to open the Apple-silicon app on
  an Intel Mac, saying so; the Intel app on Apple silicon runs under Rosetta and says it's the wrong package
  (`Rosetta.cs`). The guide says how to choose (start/install).
- **Linux is an AppImage,** which registers nothing, so Swarf offers its applications-menu entry, icon and `.swarf` MIME
  type at the first run as an AppImage, writes them under `$XDG_DATA_HOME` (or `~/.local/share`) pointing at the
  AppImage, and adds or removes them from the palette (`LinuxDesktopEntry`, `LinuxDesktopOffer`; the answer is a
  preference, C23). An entry whose AppImage has gone (it moved) follows this one, saying so; one whose AppImage is
  still there is another copy's, and Swarf asks before taking it. Swarf is an AppImage only when its own program is in
  `$APPDIR/usr/bin` with Velopack's updater beside it and `$APPIMAGE` is an AppImage file (`RunningAppImage`), never on
  `$APPIMAGE` alone, which programs started from another AppImage inherit; the start-up check proves it recognises the
  real layout. Velopack updates an AppImage by moving the new file over the old one, and if that fails asks for an
  administrator's password through `pkexec` (1.2.161's `apply_linux_impl.rs`). So Swarf offers the update, saying
  beforehand when it can see the move needs an administrator (a folder not the maker's, or another user's file in a
  sticky folder such as `/tmp`), and refuses only where nobody can replace the file: a read-only disk, or no `pkexec`
  (`AppImageUpdates`). Velopack's updater shows no dialogue when applying fails; it logs why and starts the old Swarf
  again, so Swarf notes the version it hands over and the one it hands over from, and, finding that same old version at
  the next start (another version is another copy's, or an install by hand, and says nothing), says Velopack's logged
  reason from its last run (`UpdateAttempt`), read once more after a moment if Velopack hadn't written it yet, in the
  offer of the same update if it's still the newest, and kept until dismissed. A Swarf that looks like an AppImage but
  fails `RunningAppImage`'s test (which compares real paths, symbolic links followed) says so, with the paths. In an AppImage, **Use Swarf in Claude Code** points at the released command line, as the
  one inside is mounted at a new path each run.
- **A start-up check** in the release workflow (`StartupCheck`, set by `SWARF_STARTUP_CHECK`), in two strengths.
  - **The full check, for Windows and Linux:** the packed app is started with `tests/files/4/bracket.swarf`, and must
    show its window, get an OpenGL context, open and work out the graph, mesh its result into the view's scene (none
    of the meshing pending) and draw it, then quits, 0 or 1, writing what it saw, with the node shown and its face
    count. The workflow requires the same node and face count from all four platforms (`STARTUP_SHOWN`). Windows runs the program the installer packs, on ANGLE over Microsoft's software Direct3D; Linux runs the
    AppImage itself under Xvfb with Mesa's software OpenGL, extracting and running (no FUSE on runners), and its report
    must name that AppImage as the one Swarf runs from. Its first run found that Avalonia refuses llvmpipe, leaving the
    view blank and silent; the desktop head now allows it (and SVGA3D, C4), and says when a view hasn't drawn
    (`BlankViewWatch`, C4).
  - **A weaker check, for both Macs** (`SWARF_STARTUP_CHECK_WITHOUT_VIEW` as well): GitHub's macOS runners give
    Avalonia no OpenGL, so the view can't get a context there for any build (tried on both kinds of Mac). The packed
    app (the portable zip's) is started, the Intel one under Rosetta, and passes if it shows its window, works out the
    graph and meshes its result into the view's scene (the same node and face count as the others), asking nothing of
    the view's drawing; its report begins "STARTED; the view was not checked: this runner has no
    OpenGL", which the step requires. It proves the app starts as that Mac's program (the Intel one's Rosetta check
    calls into libc at every start) and meshes the document's shape as the others do, not that it draws.
- **Windows' installer and uninstaller, run:** the release workflow installs the packed `Swarf-win-Setup.exe` silently
  on the runner (`--silent`), checks `.swarf` and `Swarf.Graph`'s open command name the installed Swarf, makes the
  maker's Open with choose another program, uninstalls silently (`Update.exe --silent uninstall`), and checks Swarf's
  keys are gone. The registry code itself is tested on Windows in CI against a throwaway tree (`FileTypeRegistryTests`).
- **New, and tried only by the workflow** until the owner has tried them on a real Intel Mac and a real Linux desktop;
  the guide and the README say so. The Intel Mac's window has been opened only on GitHub's runner, under Rosetta and
  without OpenGL, so its view has never drawn anywhere yet.

## The work: four tracks

Tracks A, B and C can run at once; D comes last. Each item is a pull request, tested, with the guide updated in the
same pull request where it changes what a maker sees (the pages, the scenes, the reference).

### A. Installers (Windows here, macOS on the MacBook)

1. **Shared packaging,** one pull request, first:
   - Velopack 1.2.161 in the desktop app: `VelopackApp.Build()…Run()` first in `Main`, its Windows hooks registering and
     removing the `.swarf` file type at install and uninstall (FileType), with no UI in them, as Velopack requires.
   - **Updates:** at start, if installed, check GitHub's releases in the background; if there's a newer one, a banner
     offers **Update and restart** or **Later**. Nothing is downloaded without asking.
   - **The version** from the tag (`v0.1.0` → `0.1.0`), stamped into every assembly; shown in **About Swarf** (B1).
   - **The command line in the install** as its own self-contained file in `cli/`, so it runs without .NET installed
     (today's `cli/` is framework-dependent, which an install without .NET can't run).
   - **Smaller:** no `.pdb` files in the publish (100 MB of SkiaSharp's and HarfBuzz's symbols).
   - `release.yml` restructured: a **guide** job (Linux) whose built site the installer jobs download, so F1 works
     offline in both; one job per platform.
2. **The Windows installer:** a `windows` job: publish win-x64 self-contained ReadyToRun, `vpk pack`, attach to the
   release. Per user, no administrator; Start menu; uninstall from Settings. Tried on a clean Windows (Windows Sandbox):
   install, open a `.swarf` by double-click, update from `0.1.0-rc.1` to `-rc.2`, uninstall.
3. **The macOS installer** (the MacBook, once A1 is merged): the `.app` bundle (Info.plist with the bundle id and the
   `.swarf` document type, an `.icns` from assets/logo/swarf-1024.png), signed with the owner's Developer ID and
   notarised by `vpk pack`, in a `macos` job on a macOS runner. The signing certificate and an app-specific password go
   in the repository's secrets (the owner's to add). Tried on a Mac that hasn't run Swarf.

### B. The app (here)

Must:
1. **About Swarf** in the palette: the version, Kerf's version, the licence, and links to the guide and to reporting a
   problem. The guide's "reporting a problem" page asks for it.

Should:
2. **A promise about `.swarf` files:** sheets saved by 0.1 open in every later version. *Changed* (owner, 17
   November 2026): only in every 0.1 release. Swarf 0.2 renames sheets to graphs and rows to nodes in the file format
   too, and refuses 0.1's files; only the owner and one tester have used 0.1, and the old names shouldn't be carried
   for good. A test opens a saved sheet of
   every example and every operation, kept in `tests/files/0.1/`, and each later release adds its own; the guide's Files
   page says so.
3. **A new Draft starts with the sides** (the faces parallel to the pull, not the top), so it works as added.
4. **The chat panel can change or forget the stored API key.**
5. **The Swarf skill ships:** in the release's assets, and in the install beside the command line.
6. **The command line's release files are named `swarf`,** one archive per platform, so nothing needs renaming.

Could:
7. **Export a chosen row,** not only the sheet's result: the palette's exports work on the selected row's solid when
   one is selected, and say which row they wrote.
8. **The inspector says how many solids a result is** ("2 solids"), as a split kept Both is.
9. **Remove Swarf from Claude Desktop,** from the palette, restoring the settings as they were.

In, decided:
10. **Sketch mode's rough edges:** placing a dimension's label by hand; a tangent arc from a line's end; selecting a
    line's end points on their own; faces keeping up during a drag; the sketch's notes drawn sharp, as #47's labels are.
11. **Holes:** counterbored, countersunk and plain holes at a constrained sketch's points (Kerf's MakeHole,
    MakeCounterBoreHole, MakeCounterSinkHole), with sizes for a few standard screws (M3 to M8) or given by hand.
    *Done on a branch (`app/holes`): `op.hole`, its points from a constrained sketch's points (kept in its result
    beside the faces), each hole into the face its point lies on; C20 and C22 say how it's built. The guide's
    "Make holes for screws" page and its scene.*

Then **feature freeze**: from here, fixes only.

### C. The web app (here)

1. **The multithreaded viewer** (handover.md): C# drives the frames and drains the pointer's events once a frame,
   keeping the single-threaded build working; checked locally and on a `web-preview` pull request.
2. **The web app's step 2** (web-app.md): sign-in for the `beta` role on every route; the single-threaded fallback where
   the page can't be isolated, with a banner; autosave to the browser's storage and a warning before closing with
   unsaved changes; Open, Save and Export in Firefox and Safari; the Content Security Policy; licence and privacy pages;
   a message where WebGL 2 is missing.
3. **Deploy on `v*`** with everything else (decided), in place of `web-v*`.

### D. Release (after the freeze)

1. **A read-through of the guide** by someone new to Swarf, following each tutorial on Windows, a Mac and the web app
   (the owner's).
2. `CHANGELOG.md`, and the README's install section (Windows, macOS, the web app, the command line).
3. **`v0.1.0-rc.1`:** the whole pipeline once, end to end: CI on every platform, the installers, an update from rc.1
   to rc.2, the guide published, the web app deployed. *rc.2 did all but the update, which waits for rc.3: rc.1 has no
   files.* Fixes, then `-rc.2` if needed.
4. **`v0.1.0`.**

## Order, and when the MacBook can start

1. **A1, shared packaging,** first (here): it changes the desktop's `Main`, its project file and `release.yml`, which the
   macOS work builds on. **The MacBook starts A3 as soon as A1 is merged;** until then it can make the `.icns` and the
   Info.plist in `packaging/macos/`, which nothing else touches.
2. **A2, the Windows installer,** then **B1, About**, so an rc can be tried early.
3. **B2 to B9,** smallest first; then **B10 and B11**, the largest, with their guide pages and scenes.
4. **C1 and C2** alongside B (they touch the browser head and the viewer, not the same files).
5. **The freeze, then D.**

## For the owner

- **Apple signing:** a Developer ID Application certificate exported as a `.p12` with its password, and an
  app-specific password for notarisation, into the repository's secrets (names given in A3's pull request).
- **Windows signing:** the owner is arranging a certificate (17 November), which would reverse decision 3. The windows
  job doesn't sign yet: how depends on the kind of certificate, and the job is a small change once that's known.
- **Left before `v0.1.0`:**
  - Install on a clean Windows, and on a Mac that hasn't run Swarf.
  - Update from rc.2 to rc.3.
  - Look over the web app in production, and invite its testers.
  - The guide's read-through (D1).
  - The certificates, then a signed rc.
  - Then the freeze, and the tag.

- **Invitations** to the web app's testers, when C is done.
