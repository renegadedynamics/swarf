import { dotnet } from './_framework/dotnet.js'

const is_browser = typeof window != "undefined";
if (!is_browser) throw new Error(`Expected to be running in a browser`);

// What the app needs, checked before .NET loads (web-app.md, step 2), each saying what's wrong rather than leaving a blank
// or frozen page. This page is the multithreaded build unless it's under /basic/, the single-threaded one.
const basic = location.pathname.includes('/basic/');
const out = document.getElementById('out');

// A page that can't be cross-origin isolated (an embedded browser, say) can't run the multithreaded build: the
// single-threaded one, which says it will freeze while Kerf works, is under /basic/.
if (!basic && !globalThis.crossOriginIsolated && !new URLSearchParams(location.search).has('scene')) {
  location.replace(new URL('basic/' + location.search, location.href));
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

// A warning before closing the tab with unsaved changes; C# says when there are some (BrowserSession).
globalThis.swarfSetUnsaved = unsaved => { globalThis.swarfUnsaved = unsaved; };
addEventListener('beforeunload', e => {
  if (globalThis.swarfUnsaved) {
    e.preventDefault();
    e.returnValue = '';
  }
});

const dotnetRuntime = await dotnet
    .withDiagnosticTracing(false)
    .withApplicationArgumentsFromQuery()
    .create();

const config = dotnetRuntime.getConfig();

// Avalonia listens for keys on its container, but a click doesn't give the container the keyboard focus (the focus
// stays on the page's body), so shortcuts such as Ctrl+K would never arrive. Focus it at the start and on every press
// inside it, the viewer's canvas included (the capture phase runs before the canvas stops the event).
out.addEventListener('pointerdown', () => out.focus({ preventScroll: true }), true);
out.focus({ preventScroll: true });

await dotnetRuntime.runMain(config.mainAssemblyName, [globalThis.location.href]);
