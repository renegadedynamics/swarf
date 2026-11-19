// Takes screenshots of the published VS Code viewer head (docs/vscode-extension.md, part 2) in headless Chrome, with no
// window on screen (CLAUDE.md). WebGL is drawn in software (SwiftShader), so the pictures show what is drawn, not how
// fast.
//
//   dotnet publish src/Kerf.Swarf.Show.Web -c Release -o <folder>
//   node tools/show-screenshots.mjs <folder>/wwwroot <scene file> <output folder>
//
// It serves the files and the scene (the page with the extension's Content Security Policy), opens the page with ?scene=, waits for the "Swarf viewer: showing" console line,
// then saves: the scene as it opens; a body focused (its name clicked); a face picked; exploded. Console lines go to
// console.txt beside them. CHROME names the browser (Chrome, or Playwright's Chrome for Testing).
import { createServer } from 'node:http';
import { readFile, writeFile, mkdir, rm } from 'node:fs/promises';
import { join, extname, normalize } from 'node:path';
import { spawn } from 'node:child_process';
import { tmpdir } from 'node:os';

const [root, sceneFile, out = 'show-screenshots'] = process.argv.slice(2);
if (!root || !sceneFile) { console.error('usage: node tools/show-screenshots.mjs <wwwroot> <scene file> [output folder]'); process.exit(2); }
const width = 1280, height = 800, port = 8651, debugPort = 9351;
const chrome = process.env.CHROME ?? 'C:/Program Files/Google/Chrome/Application/chrome.exe';
await mkdir(out, { recursive: true });

const types = { '.html': 'text/html', '.js': 'text/javascript', '.mjs': 'text/javascript', '.json': 'application/json', '.wasm': 'application/wasm',
                '.css': 'text/css', '.dat': 'application/octet-stream', '.ico': 'image/x-icon', '.png': 'image/png', '.svg': 'image/svg+xml' };
const server = createServer(async (request, response) => {
  const path = decodeURIComponent(new URL(request.url, 'http://x').pathname);
  if (path === '/scene.swarfscene') {
    response.writeHead(200, { 'Content-Type': 'application/octet-stream' }).end(await readFile(sceneFile));
    return;
  }

  const file = normalize(join(root, path === '/' ? 'index.html' : path));
  if (!file.startsWith(normalize(root))) { response.writeHead(403).end(); return; }
  if (path === '/' || path === '/index.html') {
    // As the extension serves it in the webview (vscode/src/viewer.ts): the same Content Security Policy, with 'self'
    // for the webview's own files, and the import map and script let in by a nonce.
    const nonce = 'c3dhcmYtdGVzdA==';
    const csp = [`default-src 'none'`, `script-src 'self' 'nonce-${nonce}' 'wasm-unsafe-eval'`, `style-src 'self' 'unsafe-inline'`,
                 `img-src 'self' data: blob:`, `font-src 'self' data:`, `connect-src 'self'`].join('; ');
    const html = (await readFile(join(root, 'index.html'), 'utf8'))
      .replace('<head>', `<head>\n    <meta http-equiv="Content-Security-Policy" content="${csp}">`)
      .replace(/<script type="importmap">/, `<script type="importmap" nonce="${nonce}">`)
      .replace(/<script type='module'/, `<script type='module' nonce="${nonce}"`);
    response.writeHead(200, { 'Content-Type': 'text/html', 'Cache-Control': 'no-store' }).end(html);
    return;
  }
  try {
    // No COOP or COEP: a webview has neither, and this build is single-threaded for that.
    response.writeHead(200, { 'Content-Type': types[extname(file)] ?? 'application/octet-stream', 'Cache-Control': 'no-store' }).end(await readFile(file));
  } catch { response.writeHead(404).end(); }
}).listen(port);

const profile = join(tmpdir(), 'swarf-show-screenshots-profile');
await rm(profile, { recursive: true, force: true });
const browser = spawn(chrome, ['--headless=new', '--use-angle=swiftshader', '--enable-unsafe-swiftshader',
  `--remote-debugging-port=${debugPort}`, `--user-data-dir=${profile}`, `--window-size=${width},${height}`,
  '--no-first-run', '--no-default-browser-check', 'about:blank'], { stdio: 'ignore' });

const sleep = ms => new Promise(r => setTimeout(r, ms));
const lines = [];
let socket, nextId = 1;
const pending = new Map();
const waiters = [];
try {
  let target;
  for (let i = 0; i < 50 && !target; i++) {
    await sleep(200);
    try { target = (await (await fetch(`http://127.0.0.1:${debugPort}/json/list`)).json()).find(t => t.type === 'page'); } catch { }
  }
  if (!target) throw new Error('Chrome did not start');
  socket = new WebSocket(target.webSocketDebuggerUrl);
  await new Promise((resolve, reject) => { socket.onopen = resolve; socket.onerror = reject; });
  socket.onmessage = e => {
    const m = JSON.parse(e.data);
    if (m.id && pending.has(m.id)) { pending.get(m.id)(m); pending.delete(m.id); }
    if (m.method === 'Runtime.consoleAPICalled') {
      const text = m.params.args.map(a => a.value ?? a.description ?? '').join(' ');
      lines.push(text);
      waiters.filter(w => text.startsWith(w.prefix)).forEach(w => w.resolve(text));
    }
    if (m.method === 'Log.entryAdded') lines.push(`LOG ${m.params.entry.level}: ${m.params.entry.text}`); // blocked by the policy, say
    if (m.method === 'Runtime.exceptionThrown') lines.push('EXCEPTION: ' + JSON.stringify(m.params.exceptionDetails.exception?.description ?? m.params.exceptionDetails.text));
  };
  const send = (method, params = {}) => new Promise(resolve => {
    const id = nextId++;
    pending.set(id, resolve);
    socket.send(JSON.stringify({ id, method, params }));
  });
  const waitFor = (prefix, ms) => Promise.race([
    new Promise(resolve => waiters.push({ prefix, resolve })),
    sleep(ms).then(() => { throw new Error(`no "${prefix}" line within ${ms / 1000} s`); })]);
  const shoot = async name => {
    await sleep(600);
    const r = await send('Page.captureScreenshot', { format: 'png' });
    await writeFile(join(out, name + '.png'), Buffer.from(r.result.data, 'base64'));
    console.log('saved', join(out, name + '.png'));
  };
  const mouse = (type, x, y, extra = {}) => send('Input.dispatchMouseEvent', { type, x, y, button: 'none', ...extra });
  const click = async (x, y) => {
    await mouse('mouseMoved', x, y);
    await mouse('mousePressed', x, y, { button: 'left', buttons: 1, clickCount: 1 });
    await mouse('mouseReleased', x, y, { button: 'left', buttons: 0, clickCount: 1 });
  };
  // Runs JavaScript in the page and returns its value.
  const evaluate = async expression => (await send('Runtime.evaluate', { expression, returnByValue: true })).result?.result?.value;

  await send('Runtime.enable');
  await send('Log.enable');
  await send('Page.enable');
  await send('Emulation.setDeviceMetricsOverride', { width, height, deviceScaleFactor: 1, mobile: false });
  const shown = waitFor('Swarf viewer: showing', 240000);
  await send('Page.navigate', { url: `http://localhost:${port}/?scene=scene.swarfscene` });
  console.log(await shown);
  await sleep(1500);
  await shoot('1-scene');

  // The list's second body (the boss): rows are about 30 px apart under the "bodies" label.
  await click(110, 68);
  await shoot('2-focused');
  await click(110, 68); // and back

  // A face of the plate picked: the status line says which, with its area from the mesh.
  await click(560, 560);
  await shoot('3-picked');

  // The Explode slider, all the way: the first thing in the bar, at the bottom right.
  await click(912, height - 29);
  await shoot('4-exploded');
  await click(1248, height - 29); // Fit
  await shoot('5-exploded-fitted');
} finally {
  await writeFile(join(out, 'console.txt'), lines.join('\n'));
  socket?.close();
  browser.kill();
  server.close();
}
