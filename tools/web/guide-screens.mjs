// The user guide's screenshots (docs/user-guide.md): opens each of the app's documentation scenes (DocScenes, in the
// App project) in the browser build, in headless Chrome, and saves a picture of the page when the scene says it's ready.
// The browser build draws the 3D view too (WebGL in software), so the pictures show the whole app, as a maker sees it.
// Only Node's own modules (Node 22 or later); Chrome must be installed (CHROME names it if it isn't in the usual place).
//
//   dotnet publish src/Kerf.Swarf.Browser -c Release -o artifacts/guide-browser
//   node tools/web/guide-screens.mjs artifacts/guide-browser/wwwroot site/src/assets/generated/screens window palette ...
//   node tools/web/guide-screens.mjs <wwwroot> <output folder> --from site/src/scenes.json   (every scene there is)
import { createServer } from 'node:http';
import { readFile, writeFile, mkdir, mkdtemp } from 'node:fs/promises';
import { existsSync } from 'node:fs';
import { join, extname, normalize } from 'node:path';
import { spawn } from 'node:child_process';
import { tmpdir } from 'node:os';

const [root, out, ...rest] = process.argv.slice(2);
const scenes = rest[0] === '--from' ? JSON.parse(await readFile(rest[1], 'utf8')) : rest;
if (!root || !out || scenes.length === 0) {
  console.error('usage: node tools/web/guide-screens.mjs <wwwroot> <output folder> <scene> [scene...]');
  process.exit(2);
}

const width = 1280, height = 800, port = 8660, debugPort = 9360;
const chrome = process.env.CHROME ?? [
  'C:/Program Files/Google/Chrome/Application/chrome.exe',
  '/usr/bin/google-chrome', '/usr/bin/google-chrome-stable', '/usr/bin/chromium',
  '/Applications/Google Chrome.app/Contents/MacOS/Google Chrome',
].find(existsSync);
if (!chrome) {
  console.error('No Chrome found: set CHROME to its path.');
  process.exit(2);
}

await mkdir(out, { recursive: true });

const types = { '.html': 'text/html', '.js': 'text/javascript', '.mjs': 'text/javascript', '.json': 'application/json',
  '.wasm': 'application/wasm', '.css': 'text/css', '.dat': 'application/octet-stream', '.ico': 'image/x-icon',
  '.png': 'image/png', '.svg': 'image/svg+xml' };
const server = createServer(async (request, response) => {
  const path = decodeURIComponent(new URL(request.url, 'http://x').pathname);
  const file = normalize(join(root, path.endsWith('/') ? path + 'index.html' : path));
  if (!file.startsWith(normalize(root))) { response.writeHead(403).end(); return; }
  try {
    const body = await readFile(file);
    response.writeHead(200, { 'Content-Type': types[extname(file)] ?? 'application/octet-stream', 'Cache-Control': 'no-store',
      'Cross-Origin-Opener-Policy': 'same-origin', 'Cross-Origin-Embedder-Policy': 'require-corp' });
    response.end(body);
  } catch { response.writeHead(404).end(); }
}).listen(port, '127.0.0.1');

const profile = await mkdtemp(join(tmpdir(), 'swarf-guide-'));
const browser = spawn(chrome, ['--headless=new', `--remote-debugging-port=${debugPort}`, `--user-data-dir=${profile}`,
  `--window-size=${width},${height}`, '--enable-unsafe-swiftshader', '--use-angle=swiftshader', '--no-first-run',
  '--hide-scrollbars', 'about:blank'], { stdio: 'ignore' });

const sleep = ms => new Promise(r => setTimeout(r, ms));
let failed = false;
try {
  let targets;
  for (let i = 0; i < 100 && !targets; i++) {
    try { targets = await (await fetch(`http://127.0.0.1:${debugPort}/json`)).json(); } catch { await sleep(200); }
  }
  const ws = new WebSocket(targets.find(t => t.type === 'page').webSocketDebuggerUrl);
  await new Promise(r => ws.addEventListener('open', r));
  let id = 0;
  const pending = new Map();
  const listeners = new Set();
  ws.addEventListener('message', e => {
    const m = JSON.parse(e.data);
    if (m.id && pending.has(m.id)) { pending.get(m.id)(m); pending.delete(m.id); }
    if (m.method === 'Runtime.consoleAPICalled') {
      const line = m.params.args.map(a => a.value ?? a.description ?? '').join(' ');
      for (const l of listeners) l(line);
    }
  });
  const send = (method, params = {}) => new Promise(r => { const i = ++id; pending.set(i, r); ws.send(JSON.stringify({ id: i, method, params })); });
  await send('Runtime.enable');
  await send('Page.enable');
  await send('Emulation.setDeviceMetricsOverride', { width, height, deviceScaleFactor: 1, mobile: false });

  for (const scene of scenes) {
    const started = Date.now();
    const ready = new Promise((resolve, reject) => {
      const timer = setTimeout(() => { listeners.delete(listen); reject(new Error(`the scene didn't say it was ready in 180 s`)); }, 180000);
      const listen = line => {
        if (line === `Swarf docs: ready ${scene}`) { clearTimeout(timer); listeners.delete(listen); resolve(); }
        else if (line.startsWith('Swarf docs: no scene') || line.startsWith(`Swarf docs: failed ${scene}:`)) {
          clearTimeout(timer); listeners.delete(listen); reject(new Error(line));
        }
      };
      listeners.add(listen);
    });
    await send('Page.navigate', { url: `http://127.0.0.1:${port}/?scene=${encodeURIComponent(scene)}` });
    try {
      await ready;
      await sleep(1500); // a few frames for the view to draw what it was given
      const shot = await send('Page.captureScreenshot', { format: 'png' });
      await writeFile(join(out, `${scene}.png`), Buffer.from(shot.result.data, 'base64'));
      console.log(`${scene}: ${((Date.now() - started) / 1000).toFixed(1)} s`);
    } catch (e) {
      console.error(`${scene}: ${e.message}`);
      failed = true;
    }
  }
  ws.close();
} finally {
  browser.kill();
  server.close();
}
process.exit(failed ? 1 : 0);
