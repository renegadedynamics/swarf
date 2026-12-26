# Plan: Swarf as a web app

*Written 16 November 2026, at the owner's request: "release this as a web app, hosted in Azure, on free credits during
beta testing if possible." The owner's answers to its questions, the same day, are under "Decided".*

## In short

- **Host it on Azure Static Web Apps, Free plan: it costs nothing**, so the credits aren't needed for hosting at all.
  The browser head is static files (about 9 MB compressed at spike A, a little more now that STEP export is in), with
  no server of Swarf's: Kerf runs in the maker's browser. Static Web Apps sets the headers the multithreaded build
  needs (COOP and COEP, C4), serves from a global edge with free TLS, deploys from GitHub Actions, and gives
  previews of pull requests and sign-in for an invite-only beta.
- **The Free plan's limits are ample for a beta:** 100 GB of downloads a month (roughly 10,000 first visits; returning
  visitors load from their cache), 250 MB per environment (two builds fit many times over), 15,000 files, 2 custom
  domains, 3 preview environments, 25 invited users. *Its one hard edge:* past 100 GB in a month the site stops being
  served rather than billing. If the beta grows near that, the Standard plan (billed per app per month, with overage
  at $0.20 per GB) is where the credits would go.
- **Before any of it, CI must be green again.** It has failed on `main` since #7 (15 November), so nothing was saying
  when something broke. Two causes today: the browser builds fail trimming since the chat panel came in (Kerf.Swarf.Chat's
  JSON serialisation and the Anthropic SDK give trim warnings, which are errors), and the desktop job builds the
  `swarf` command line through an MSBuild call that never restored it.
- **Two things to prove on a real deployment first** (step 1), because the documentation and forums disagree: that
  Static Web Apps serves the build's own Brotli files (`.br`) as such, and that the COOP and COEP headers give a
  cross-origin-isolated page, so the multithreaded build starts.

## Why Static Web Apps

| | Static Web Apps (Free) | Storage static website | App Service (Free F1) |
|---|---|---|---|
| Cost | Nothing | Pennies, but... | Nothing |
| COOP and COEP headers | Yes (`staticwebapp.config.json`) | **No** without Front Door (paid) | Yes |
| Global edge, free TLS, custom domain | Yes, yes, 2 | Needs a CDN | Limited; no free TLS for a custom domain |
| Deploy from GitHub, previews of PRs | Built in | By hand | By hand |
| Sign-in for an invite-only beta | Built in (GitHub, Microsoft) | No | Easy Auth, more setting up |

A Swarf server isn't needed and isn't wanted: the owner prefers that Swarf doesn't make requests on the maker's behalf
(C21). The one network call a maker can choose is the chat panel's, from their browser straight to Anthropic with their
own key.

## The steps

### 0. CI green (a day or less)

- **Trimming:** give Kerf.Swarf.Chat's JSON a source-generated `JsonSerializerContext` (Conversation, ChatTools,
  Showcase), so trimming can see the types. The Anthropic SDK's own warnings (IL2104) are the SDK's: keep the assembly
  whole (`TrimmerRootAssembly`), which costs some download, and test the panel in the browser (step 3) rather than
  hiding the warning.
- **The command line in the desktop build:** restore it before the MSBuild call (or have CI restore the solution).
- Make CI's failure visible: a badge in the README, and branch protection on `main` requiring it, so a red build
  can't be merged unseen.

### 1. A trial deployment (half a day; the owner creates the Azure resource)

Deploy today's multithreaded build by hand to a Free Static Web App and check, in Chrome, Edge, Firefox and Safari:

- `crossOriginIsolated` is true and the app starts (COOP `same-origin`, COEP `require-corp` from `globalHeaders`).
- `_framework` files arrive with `Content-Encoding: br`, and their sizes match the `.br` files. If Static Web Apps
  won't serve them, either let it compress on the fly (check the ratio) or have the loader fetch the `.br` files and
  decompress them in JavaScript, as Microsoft's Blazor guidance does.
- MIME types for `.wasm`, `.dat` and `.mjs`; the time to start, cold and cached, on a typical connection.

If the headers can't make the page cross-origin isolated, a service worker that adds them is the known fallback.

### 2. The web app's own needs (about a week)

*Built (release-0.1.0.md, C2), 16 November 2026; what follows is the plan, and "As built" below it says what changed.*

- **Two builds, one site.** The multithreaded build at the root; the single-threaded build (C4) under `/basic/`, which
  the page loads when it isn't cross-origin isolated (an embedded browser, an old Safari), with a banner saying the app
  will freeze while Kerf works. Wrong must be loud: the banner says so, rather than the app just feeling stuck.
- **Never lose work.** Save the open sheet to the browser's storage (the origin-private file system) as it changes, offer
  it back on the next visit, and warn before closing a tab with unsaved changes. A browser tab is easily closed, and
  most testers will try that before they try Save.
- **Files in every browser.** Open, Save and Export use Avalonia's storage provider. Chrome and Edge have the file
  system API; Firefox and Safari don't, so check what Avalonia falls back to and, where it can't save, download the file
  instead (a sheet, STL, 3MF or STEP).
- **Starting up.** Progress on the splash while about 10 MB downloads; cache headers so the fingerprinted
  `_framework` files are kept for a year (`immutable`) and `index.html` is always checked, so a new deployment is
  picked up on the next visit. The version (and commit) in the app's About.
- **Saying what isn't supported.** No WebGL 2: a page saying so, not a blank canvas. A phone-sized screen: a note
  that Swarf needs a keyboard and a mouse or trackpad.
- **Security headers:** a Content Security Policy (scripts from the site only, plus `'wasm-unsafe-eval'` for .NET's
  WebAssembly; connections to the site only for the first beta, `api.anthropic.com` added with the chat panel; no framing), `X-Content-Type-Options: nosniff`, and a
  strict referrer policy. They matter more once a key is kept in the browser (step 3).
- **Licences and privacy, in the site.** NOTICE as a page (Apache 2.0; Kerf.Kernel's LGPL 2.1 with Open CASCADE's
  exception and how to rebuild with a changed Kerf, as C2 requires; Lucide's ISC; Inter's OFL), and a short privacy
  note: sheets and any API key stay in the maker's browser; nothing is sent to Swarf; the chat panel talks to
  Anthropic directly. The interpreted build only, as C2 said then. *Changed* (owner, 19 November 2026; C2): the site
  ships compiled ahead of time, Kerf.Kernel's code inside `dotnet.native.wasm`, and serves the LGPL 2.1 and the Open
  CASCADE exception under `/licences/` beside LICENSE and NOTICE (checked by `tools/web/site.mjs`); About links to them
  and to the exact source the app was built from.

**As built:**

- **The site** is put together by `tools/web/site.mjs` (web.yml runs it; `serve.mjs` then serves it with its headers):
  the multithreaded build at the root, the single-threaded one under `/basic/`, `signin.html`, `privacy.html`,
  `licences.html` with `LICENSE.txt` and `NOTICE.txt`, and `staticwebapp.config.json`.
- **Sign-in:** every route needs the `beta` role except those pages, the stylesheet, logo and icon; a 401 or 403 goes to
  `signin.html` (GitHub or Microsoft, and what to do when signed in without an invitation). Previews are behind it too.
- **The Content Security Policy:** scripts from the site only, plus `'wasm-unsafe-eval'` and the hash of each build's
  import map (the .NET SDK writes it inline into `index.html`; site.mjs works the hashes out, from the text as the
  browser parses it, LF line ends). Styles allow `'unsafe-inline'` (Avalonia's and the splash's), connections the site
  only, no framing. Checked in headless Chrome: no violations.
- **The fallback:** main.js sends a page that isn't cross-origin isolated to `/basic/`; that build (compiled with
  `SWARF_SINGLE_THREADED`) says in the banner that it stops responding while Kerf works. Without WebGL 2, main.js shows
  a message and doesn't start .NET.
  - *Mended 19 November 2026* (it never worked in 0.1: the AOT spike found it, [write-up](spikes/browser-aot.md)). main.js
    imported .NET's `dotnet.js` statically, and the multithreaded one asserts as it loads that the page can share
    memory, so a page that wasn't isolated showed an error and the splash before main.js's check ran. Now main.js
    checks first and imports `dotnet.js` after. It knows which build it is from the import map (only the multithreaded
    build has a worker module), not from the address. The page goes to the same address under `/basic/` (the rest of
    the path, the query and the hash), once it has asked that `/basic/index.html` is there: a site without it, or a
    server that sends `/basic/` back to the multithreaded build, gets a plain message rather than a missing page or a
    loop. No WebAssembly at all (turned off by a policy or a locked-down mode) gets a plain message too, as does a
    runtime that fails to load or start.
  - **Tested in CI** (`browser-fallback`): the two builds are put together as the site and started in headless Chrome
    by `tools/web/check-fallback.mjs`, isolated, not isolated, not isolated without `/basic/`, and without WebAssembly.
    A browser too old for module scripts still shows only the splash: main.js never runs there.
- **Never lose work:** `BrowserSession` keeps the sheet in local storage (a second after the last change) while it has
  unsaved changes, forgets it once saved, offers it back on the next visit (opened as unsaved), and tells main.js when
  there are unsaved changes, which asks before the tab closes. Local storage, not the origin-private file system: a
  sheet is small, and it's synchronous. If storage refuses, the banner says the sheet isn't kept.
- **Files in Firefox and Safari:** Avalonia's polyfill there saved "[object Object]" in place of the file (its download
  writer takes data, and Avalonia's stream sends write commands), so where there's no `showSaveFilePicker`, Save and
  the exports download the bytes themselves (`StorageFiles.Download`). Open uses the polyfill's file input. Checked
  with the File System Access API removed in Chrome; not yet in Firefox or Safari themselves.
- **Not done:** progress on the splash, and the note for phone-sized screens.

### 3. The chat panel in the browser (two or three days; can follow the first beta)

Roadmap step 11, front end 4, already says how: the page calls the API directly with the maker's key, sending the
header that allows it from a browser; the key is kept in the site's storage only after the maker agrees, with a way to
forget it. Check that the Anthropic C# SDK streams over the browser's `fetch` in WebAssembly, and that attachments
(pictures, PDFs) work. The CSP above narrows what could read the key.

### 4. Deployment from GitHub (a day)

A `web.yml` workflow: publish both browser builds, each in a clean folder (spike A: switching threads over an old
`obj/` gives a runtime that fails at start-up); assemble the site with `staticwebapp.config.json`, the licence and
privacy pages; deploy with Azure's `static-web-apps-deploy` action, skipping its own build. The owner puts the
deployment token in the repository's secrets.

- **Pull requests** deploy nothing. Those labelled `web-preview` did until December 2026, when GitHub's minutes became
  the limit (owner, 1 December 2026).
- **Production:** deployed from a release's tag (`v0.1.0` and so on), the same tag as the installers and the command
  line's releases (decided: one tag for everything, release-0.1.0.md). A tag with a hyphen (`v0.1.0-rc.3`) deploys to
  the preview called `prerelease` instead, which holds one of the three places, so production stays the latest
  release (owner, 17 November 2026, with release branches). A tag that starts with `web-` (`web-0.13.0-1`) deploys the web
  app alone to a third place, `next`, to try the next version while `prerelease` holds a candidate.

### 5. The beta (ongoing)

- **Who:** invite-only (decided): Static Web Apps' sign-in (GitHub or Microsoft accounts) and a `beta` role on every
  route, with up to 25 invitations, which the owner sends from the Azure portal.
- **Where:** `<name>.azurestaticapps.net` for now (decided); a domain of the owner's later, with free TLS.
- **Feedback:** a Feedback item in the palette opening a GitHub issue form, with the version and browser filled in,
  and a "Copy diagnostics" for errors. No analytics or telemetry.
- **What testers should know:** the browser is 12–17× slower than the desktop at Kerf's work (spike A); large models
  may take seconds per change; holes and the constrained sketch are coming with Kerf 0.8.0.
- An Azure budget alert at a few pounds, so any charge is seen at once (there shouldn't be one on Free).

## What the owner needs to do

1. An Azure subscription (the credits' one is fine), and a Static Web App on the **Free** plan in it, with "Other" as
   the deployment source (the workflow deploys with a token).
2. Put the deployment token in the repository's secrets as `AZURE_STATIC_WEB_APPS_API_TOKEN`.
3. If a domain: a CNAME record to the app's address.
4. Invite the testers (Static Web Apps → Role management → Invite, role `beta`).

## The trial (16 November 2026)

The app was created (`swarf`, Free, East US 2; West Europe refused new apps) and PR #55's preview deployed by
`.github/workflows/web.yml`. **Hosting works:** COOP and COEP make the page cross-origin isolated, Static Web Apps
serves the build's own `.br` files (about 10.6 MB a first visit), the MIME types and caching are right. **But the 3D
view is blank in the multithreaded build:** the viewer's frame loop calls C# synchronously from the browser's main
thread, which multithreaded .NET forbids, and no runtime setting allows it (see [handover.md](handover.md)). The
single-threaded build draws it. The owner chose to make the viewer work multithreaded before the first beta, rather
than ship the single-threaded build first.

**Fixed (release-0.1.0.md, C1):** C# drives the frames. `BrowserViewer` awaits a promise webgl.js resolves on each
animation frame, takes the pointer's events queued since in one call, and draws; webgl.js never calls C#. A frame's
WebGL calls are recorded by `BrowserGl` and replayed by webgl.js in one call, as each call from the deputy thread is a
task of its own on the main thread and the browser showed frames half drawn between them; the few calls that return a
handle (a new mesh or label texture) flush the record first, and the drawing buffer is preserved so a frame split there
is drawn over, not on black. Checked with `tools/browser-screenshots.mjs` on both builds: picking, the toolbar,
highlights, orbiting, the view cube, sections, hidden edges and box selection. Seen then: in the multithreaded build,
the palette's search box sometimes starts with the "k" of Ctrl+K. *Looked into* (November 2026), the likely cause:
Avalonia.Browser's `keydown` listener (in its `avalonia.js`) calls `preventDefault()` only once the promise from
.NET's key handler settles. In the multithreaded build that handler runs on the UI thread, so the answer can come after
the browser has finished with the event; the key is then treated as not handled, and its text reaches Swarf after the
palette has taken the focus. (Avalonia's .NET side wasn't decompiled to confirm the last step, and it hasn't been
reproduced in a real browser here.) The palette now ignores the opening key's character ("k", or the space of Space)
when it arrives before any key has come down in its box, since a key typed on purpose always comes down first; the
headless tests replay that order of events, and fail without the fix.

## Decided (owner, 16 November 2026)

1. **The beta is invite-only:** Static Web Apps' sign-in and a `beta` role on every route, up to 25 testers.
2. **The Azure address for now** (`<name>.azurestaticapps.net`); a domain later.
3. **The chat panel comes after the first beta:** step 3 waits. The first beta's site connects to nothing but itself.
4. **Production deploys from a tag** (as the command line's releases do); pull requests still get previews. *Changed*
   (owner, 17 November 2026): also by hand from `main`, for a demo before the first tag; *changed back* the same day,
   with release branches: only a release's tag deploys production, and a candidate's goes to a preview.
5. **CI's fixes go first** (step 0), ahead of the rest.

## Risks

- **Static Web Apps and Brotli:** if it neither serves the `.br` files nor compresses well, the first visit triples
  (about 30 MB). Step 1 finds out; the loader's own decompression is the fix.
- **Safari:** cross-origin isolation is supported, but WebAssembly threads there are the least tried; the
  single-threaded build is the fallback.
- **Speed:** the browser is far slower than the desktop until AOT runs (Kerf request 1 from spike A). Testers should
  hear it from us first. *Since the AOT spike* ([write-up](spikes/browser-aot.md)) the deployed builds are compiled
  ahead of time: about 3.5 times slower than the desktop rather than 20, for a 21 MB first download rather than 11.
- **The Free plan's quota:** the site stops when it's used up. The budget alert and Azure's usage figures give
  warning; moving to Standard is a setting, not a migration.
- **The Free plan's size:** 250 MB for each environment, which two builds no longer fit "many times over": compiled ahead of
  time, each build's main file alone is 104 MB, and v0.12.0-rc.1's site was 413 MB and refused. *Settled* (owner, 23 December
  2026): site.mjs leaves out the gzip copies and source maps, and `/basic/` ships interpreted, which made 220 MB; it
  fails by name if the site outgrows the limit. *Reached with Kerf 0.13.1* (252 MB), so only the Brotli copies of the `.wasm`
  and `.dat` files are shipped (owner, 26 December 2026): about 50 MB. main.js asks for them by name and the browser unpacks
  them, as `staticwebapp.config.json` names their encoding. Each deploy starts the site as put together, then checks that the
  host names the encoding. If Azure won't, the fallbacks are gzip copies unpacked in main.js, or the Standard plan (500 MB).
- **The hang:** the multithreaded build sometimes hangs as it starts, in headless Chrome at least. The AOT spike saw it
  on loading the page again in the same tab; it isn't the reload: a first visit in a fresh Chrome hangs too. Looked into
  for an hour (19 November 2026, with the fallback's fix), on an M1 Pro with Playwright's Chrome for Testing (build
  1243), not in a headed browser:
  - **How often:** 4 in 12 fresh start-ups of the build from `main`, and 4 in 20 with the fallback's fix, so not the
    fix's doing. The machine was busy (two hung renderers left from the spike's runs were spinning throughout), which
    may make it likelier. The single-threaded build has never hung.
  - **What it is:** the renderer sits at 100% of a core and stops answering Chrome's debugging protocol. Paused
    through the protocol, the page's main thread is in .NET's runtime: a JavaScript promise resolving into .NET
    (`complete_task_wrapper`, then `mono_wasm_invoke_jsexport_async_post`) calls `malloc`, which spins waiting for a
    lock (the main thread can't block, so it spins and runs other threads' queued calls meanwhile); one of those calls
    spins on a lock in its turn. A macOS sample shows a worker thread blocked in a wait inside WebAssembly at the same
    time. That looks like a deadlock in the runtime's threads (a worker holding the lock and waiting on the main
    thread), not in Swarf's code; the names below `malloc` are stripped in the published build, so which locks isn't
    known.
  - **Not done:** a fix (none is small and sure from here); a headed browser, Firefox or Safari; a debug build of the
    runtime with names, which would say which locks. A person who meets it sees the splash for ever, and reloading
    may start it. CI's fallback check tries the multithreaded start-up twice, warning on the first failure, so it shows
    up in the run's annotations without failing it at random.
