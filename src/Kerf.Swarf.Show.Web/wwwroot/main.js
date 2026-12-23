import { dotnet } from './_framework/dotnet.js'

// The Swarf viewer's page (docs/vscode-extension.md, part 2). Scenes come in three ways, all handed to .NET as bytes:
//   - VS Code's webview: the extension posts { type: 'scene', bytes } and { type: 'theme', dark };
//   - a scene file dropped on the page;
//   - ?scene=<address> fetched once, for trying the viewer in a browser.
// The page tells the extension when it's ready and when a scene couldn't be shown, through acquireVsCodeApi().

const out = document.getElementById('out');
const vscode = typeof acquireVsCodeApi === 'function' ? acquireVsCodeApi() : null;
let exports = null;
const waiting = [];

function stop(message) {
  out.replaceChildren();
  const box = document.createElement('div');
  Object.assign(box.style, { maxWidth: '36rem', margin: '15vh auto', padding: '0 1rem', font: '15px/1.55 system-ui, sans-serif' });
  box.textContent = message;
  out.append(box);
  vscode?.postMessage({ type: 'problem', message });
  throw new Error(message);
}

if (!document.createElement('canvas').getContext('webgl2')) {
  stop('The Swarf viewer needs WebGL 2 to draw, and it isn\'t available here: check that hardware acceleration is on.');
}

function scene(bytes) {
  const data = bytes instanceof Uint8Array ? bytes : new Uint8Array(bytes);
  if (exports) {
    exports.Kerf.Swarf.Show.Web.Program.Scene(data);
  } else {
    waiting.push(data);
  }
}

function dark() {
  // VS Code marks its theme on the webview's body; elsewhere, the system's.
  const c = document.body.classList;
  if (c.contains('vscode-dark') || c.contains('vscode-high-contrast')) return true;
  if (c.contains('vscode-light') || c.contains('vscode-high-contrast-light')) return false;
  return matchMedia('(prefers-color-scheme: dark)').matches;
}

globalThis.swarfShowReady = () => vscode?.postMessage({ type: 'ready' });
globalThis.swarfShowProblem = message => {
  console.error(`Swarf viewer: ${message}`);
  vscode?.postMessage({ type: 'problem', message });
};

// How the mouse moves the view (VS Code's swarf.viewer.navigation and swarf.viewer.trackpad): the latest kept until
// the view exists.
let steering = null;
function steer(m) {
  steering = m;
  if (exports) exports.Kerf.Swarf.Show.Web.Program.Navigation(String(m.preset ?? ''), !!m.trackpad);
}

addEventListener('message', e => {
  const m = e.data;
  if (m?.type === 'scene' && m.bytes) scene(m.bytes);
  else if (m?.type === 'navigation') steer(m);
  // A view command a VS Code key sent (the extension's keybindings): the page handles no key itself, as VS Code is sent
  // every key the viewer gets.
  else if (m?.type === 'view' && exports) exports.Kerf.Swarf.Show.Web.Program.View(String(m.command ?? ''));
  else if (m?.type === 'theme' && exports) exports.Kerf.Swarf.Show.Web.Program.Theme(!!m.dark);
});
addEventListener('dragover', e => e.preventDefault());
addEventListener('drop', async e => {
  e.preventDefault();
  const file = e.dataTransfer?.files?.[0];
  if (file) scene(new Uint8Array(await file.arrayBuffer()));
});

const runtime = await dotnet.withDiagnosticTracing(false).create();
const config = runtime.getConfig();
exports = await runtime.getAssemblyExports(config.mainAssemblyName);
out.addEventListener('pointerdown', () => out.focus({ preventScroll: true }), true);
exports.Kerf.Swarf.Show.Web.Program.Theme(dark());
new MutationObserver(() => exports.Kerf.Swarf.Show.Web.Program.Theme(dark())).observe(document.body, { attributes: true, attributeFilter: ['class'] });
for (const data of waiting.splice(0)) exports.Kerf.Swarf.Show.Web.Program.Scene(data);
if (steering) steer(steering);

const address = new URLSearchParams(location.search).get('scene');
if (address) {
  fetch(address).then(r => r.ok ? r.arrayBuffer() : Promise.reject(new Error(`${r.status} ${r.statusText}`)))
    .then(scene, e => globalThis.swarfShowProblem(`The scene at ${address} couldn't be fetched: ${e.message}`));
}

await runtime.runMain(config.mainAssemblyName, []);
