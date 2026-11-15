// Takes screenshots of the published browser head in headless Chrome, with no window on screen (CLAUDE.md: tests and
// screenshots are headless). WebGL is drawn in software (SwiftShader), so the pictures show what is drawn, not how fast.
//
//   dotnet publish src/Kerf.Swarf.Browser -c Release -o <folder>
//   node tools/browser-screenshots.mjs <folder>/wwwroot <output folder>
//
// It serves the files, opens the page, waits for the demo's "Swarf demo:" console line, then saves: the view as it
// opens; hovering the middle of the view; after clicking there; after clicking the view cube's top; and during and
// after a drag. Console lines
// go to console.txt beside them. Only the Chrome it started (with its own throwaway profile) is stopped.
import { createServer } from 'node:http';
import { readFile, writeFile, mkdir, rm } from 'node:fs/promises';
import { join, extname, normalize } from 'node:path';
import { spawn } from 'node:child_process';
import { tmpdir } from 'node:os';

const [root, out = 'screenshots'] = process.argv.slice(2);
if (!root) { console.error('usage: node tools/browser-screenshots.mjs <wwwroot> [output folder]'); process.exit(2); }
const width = 1280, height = 800, port = 8650, debugPort = 9350;
const chrome = process.env.CHROME ?? 'C:/Program Files/Google/Chrome/Application/chrome.exe';
await mkdir(out, { recursive: true });

const types = { '.html': 'text/html', '.js': 'text/javascript', '.json': 'application/json', '.wasm': 'application/wasm',
                '.css': 'text/css', '.dat': 'application/octet-stream', '.ico': 'image/x-icon', '.png': 'image/png' };
const server = createServer(async (request, response) => {
  const path = decodeURIComponent(new URL(request.url, 'http://x').pathname);
  const file = normalize(join(root, path === '/' ? 'index.html' : path));
  if (!file.startsWith(normalize(root))) { response.writeHead(403).end(); return; }
  try {
    response.writeHead(200, { 'Content-Type': types[extname(file)] ?? 'application/octet-stream', 'Cache-Control': 'no-store' })
            .end(await readFile(file));
  } catch { response.writeHead(404).end(); }
}).listen(port);

const profile = join(tmpdir(), 'swarf-screenshots-profile');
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
    await sleep(400); // a few animation frames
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

  await send('Runtime.enable');
  await send('Page.enable');
  await send('Emulation.setDeviceMetricsOverride', { width, height, deviceScaleFactor: 1, mobile: false });
  const ready = waitFor('Swarf demo:', 240000);
  await send('Page.navigate', { url: `http://localhost:${port}/` });
  console.log(await ready);
  await shoot('1-opened');

  // The viewer fills the window above a two-line status bar; its middle is over the part.
  const [cx, cy] = [width / 2, (height - 50) / 2];
  await mouse('mouseMoved', cx, cy);
  await shoot('2-hover');
  await click(cx, cy);
  await mouse('mouseMoved', cx + 200, cy + 150);
  await shoot('3-selected');
  // The view cube: 110 px square, 12 px from the top right; the middle of its top face sits in the upper part.
  const [left, top] = [width - 12 - 110, 12];
  await mouse('mouseMoved', left + 55, top + 30);
  await shoot('4-cube-hover');
  await click(left + 55, top + 30);
  await sleep(600);
  await shoot('5-cube-clicked');
  // A drag orbits about the point under the cursor, with the pivot marker shown until the button is released.
  await mouse('mousePressed', cx, cy, { button: 'left', buttons: 1, clickCount: 1 });
  for (let i = 1; i <= 10; i++) await mouse('mouseMoved', cx - i * 12, cy + i * 8, { button: 'left', buttons: 1 });
  await shoot('6-orbiting');
  await mouse('mouseReleased', cx - 120, cy + 80, { button: 'left', buttons: 0, clickCount: 1 });
  await mouse('mouseMoved', cx - 300, cy + 200);
  await shoot('7-orbited');
} catch (e) {
  lines.push('FAILED: ' + e.message);
  console.error(e.message);
  process.exitCode = 1;
} finally {
  await writeFile(join(out, 'console.txt'), lines.join('\n') + '\n');
  socket?.close();
  browser.kill();
  server.close();
}
