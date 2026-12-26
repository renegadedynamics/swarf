// No static import of .NET's dotnet.js: the multithreaded build's asserts, as it loads, that the page can share memory
// between threads, so on a page that can't (one that isn't cross-origin isolated) it would fail before anything here
// ran, and the page would never reach the single-threaded build. It's imported at the end, once the checks have passed.

const is_browser = typeof window != "undefined";
if (!is_browser) throw new Error(`Expected to be running in a browser`);

// What the app needs, checked before .NET loads (web-app.md, step 2), each saying what's wrong rather than leaving a blank
// or frozen page.
const out = document.getElementById('out');

// This build's own folder: main.js sits at its root, which is the site's root for the multithreaded build and /basic/
// for the single-threaded one.
const here = new URL('./', import.meta.url);

// Which build this is, from the import map the .NET SDK writes into index.html: only the multithreaded build has a
// worker module. Asked of the build rather than of the address, so the single-threaded build runs wherever it's served.
const threaded = (() => {
  try {
    const map = JSON.parse(document.querySelector('script[type="importmap"]')?.textContent || '{}');
    return Object.keys(map.imports ?? {}).some(name => name.endsWith('/dotnet.native.worker.mjs'));
  } catch {
    return false;
  }
})();

// Both builds are WebAssembly, so without it (turned off by a policy or a locked-down mode) neither can start.
if (typeof WebAssembly !== 'object') {
  stop('Swarf runs on WebAssembly, and this browser doesn\'t have it or has it turned off (some browsers turn it off in ' +
       'a locked-down or extra-secure mode, or by an organisation\'s policy). Try a recent Chrome, Edge, Firefox or ' +
       'Safari with WebAssembly allowed, or use the desktop app.');
}

// A page that can't be cross-origin isolated (an embedded browser, say) can't run the multithreaded build: the
// single-threaded one, which says it will freeze while Kerf works, is under /basic/.
if (threaded && !globalThis.crossOriginIsolated) await toBasic();

async function toBasic() {
  const basic = new URL('basic/', here);
  const cant = 'Swarf\'s full version needs a page that can be cross-origin isolated, and this one can\'t be (an app ' +
               'that embeds a browser often can\'t). ';
  const elsewhere = 'Try a recent Chrome, Edge, Firefox or Safari on its own, or use the desktop app.';
  // Already under /basic/ (a server that sent it to this build): going again would go round in circles.
  if (here.pathname.endsWith('/basic/')) stop(cant + 'Its basic version isn\'t on this site either. ' + elsewhere);
  // Asked first, so a site without it gets a plain message rather than a missing page.
  const there = await fetch(new URL('index.html', basic), { cache: 'no-store' }).then(r => r.ok, () => false);
  if (!there) stop(cant + 'Its basic version isn\'t on this site either. ' + elsewhere);
  // The same page there: the rest of the path (index.html, if it was asked for), the query (a scene, say) and the hash.
  // Set as the path rather than resolved from it, so no address can take the page off this site.
  const target = new URL(basic);
  if (location.pathname.startsWith(here.pathname)) target.pathname += location.pathname.slice(here.pathname.length);
  target.search = location.search;
  target.hash = location.hash;
  location.replace(target);
  await new Promise(() => { }); // the page is going
}

// The 3D view draws with WebGL 2; without it, Swarf can't show a model.
if (!document.createElement('canvas').getContext('webgl2')) {
  stop('Swarf needs WebGL 2 to show its 3D view, and this browser doesn\'t have it (or has it turned off). ' +
       'Try a recent Chrome, Edge, Firefox or Safari, check that hardware acceleration is on, or use the desktop app.');
}

function stop(message) {
  out.replaceChildren();
  const box = document.createElement('div');
  Object.assign(box.style, { maxWidth: '36rem', margin: '15vh auto', padding: '0 1rem', font: '16px/1.55 system-ui, sans-serif' });
  const heading = document.createElement('h2');
  heading.textContent = 'Swarf can\'t start here';
  const text = document.createElement('p');
  text.textContent = message;
  const link = document.createElement('a');
  link.href = 'https://github.com/renegadedynamics/swarf/releases';
  link.textContent = 'Download the desktop app';
  box.append(heading, text, link);
  out.append(box);
  throw new Error(message);
}

// Saving where there's no save picker (Firefox, Safari): the file is downloaded (BrowserSession, StorageFiles.Download).
globalThis.swarfCanPickToSave = () => 'showSaveFilePicker' in globalThis;
globalThis.swarfDownload = (view, name) => {
  const url = URL.createObjectURL(new Blob([view.slice()])); // slice() copies out of the WebAssembly heap
  const link = document.createElement('a');
  link.href = url;
  link.download = name;
  link.click();
  setTimeout(() => URL.revokeObjectURL(url), 60000);
};

// Report a problem's mail link (C23): followed by a link clicked, which hands it to the maker's mail program without
// leaving the page or opening an empty tab. False where the page couldn't follow it.
globalThis.swarfOpenMail = href => {
  try {
    const link = document.createElement('a');
    link.href = href;
    link.click();
    return true;
  } catch {
    return false;
  }
};

// Web Locks for recovery copies (WebRecoveryStore): a lock taken is held until the tab closes or crashes, when the
// browser lets go of it, so another tab can tell a copy still in use from one left behind.
globalThis.swarfHasLocks = () => !!globalThis.navigator?.locks;
globalThis.swarfHoldLock = name => new Promise(resolve => {
  navigator.locks.request(name, { ifAvailable: true }, lock => {
    resolve(lock !== null);
    // Held for as long as the tab is open: the promise never settles.
    return lock === null ? undefined : new Promise(() => {});
  }).catch(() => resolve(false));
});

// A warning before closing the tab with unsaved changes; C# says when there are some (BrowserSession).
globalThis.swarfSetUnsaved = unsaved => { globalThis.swarfUnsaved = unsaved; };
addEventListener('beforeunload', e => {
  if (globalThis.swarfUnsaved) {
    e.preventDefault();
    e.returnValue = '';
  }
});

// .NET itself, now the checks have passed. If it can't load or start, the page says so rather than keeping its splash.
//
// The site as deployed holds only the Brotli copies of the big files (.wasm and .dat), as the plain ones took it past what
// its host allows (tools/web/site.mjs, which says so in the page). They are asked for by name, and the browser unpacks them,
// as the host names their encoding. The build's own checksum is of the unpacked file, so one sent any other way is refused.
const compressed = document.querySelector('meta[name="swarf-compressed"]')?.content === 'br';
async function fetchCompressed(url, integrity) {
  const response = await fetch(url + '.br', { credentials: 'same-origin', ...(integrity ? { integrity } : {}) });
  if (!response.ok) throw new Error(`${response.status} for ${url}.br`);
  // Named here, as WebAssembly is compiled while it arrives only when it's called that, and hosts don't know what .br holds.
  return new Response(response.body, { headers: { 'Content-Type': /\.wasm$/.test(url) ? 'application/wasm' : 'application/octet-stream' } });
}

let dotnetRuntime;
try {
  const { dotnet } = await import('./_framework/dotnet.js');
  if (compressed) {
    // Anything else (.NET's own scripts) is left to .NET.
    dotnet.withResourceLoader((type, name, url, integrity) => /\.(wasm|dat)$/.test(url) ? fetchCompressed(url, integrity) : undefined);
  }

  dotnetRuntime = await dotnet
      .withDiagnosticTracing(false)
      .withApplicationArgumentsFromQuery()
      .create();
} catch (e) {
  console.error(e);
  stop(`Swarf couldn't start its runtime in this browser (${e?.message ?? e}). Try a recent Chrome, Edge, Firefox or ` +
       'Safari, or use the desktop app.');
}

const config = dotnetRuntime.getConfig();

// Avalonia listens for keys on its container, but a click doesn't give the container the keyboard focus (the focus
// stays on the page's body), so shortcuts such as Ctrl+K would never arrive. Focus it at the start and on every press
// inside it, the viewer's canvas included (the capture phase runs before the canvas stops the event).
out.addEventListener('pointerdown', () => out.focus({ preventScroll: true }), true);
out.focus({ preventScroll: true });

await dotnetRuntime.runMain(config.mainAssemblyName, [globalThis.location.href]);
