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

const types = { '.html': 'text/html', '.js': 'text/javascript', '.mjs': 'text/javascript', '.json': 'application/json', '.wasm': 'application/wasm',
                '.css': 'text/css', '.dat': 'application/octet-stream', '.ico': 'image/x-icon', '.png': 'image/png' };
// A site put together by tools/web/site.mjs carries its headers (the Content Security Policy too): served with them.
const config = await readFile(join(root, 'staticwebapp.config.json'), 'utf8').then(JSON.parse, () => null);
const server = createServer(async (request, response) => {
  const path = decodeURIComponent(new URL(request.url, 'http://x').pathname);
  const file = normalize(join(root, path === '/' ? 'index.html' : path));
  if (!file.startsWith(normalize(root))) { response.writeHead(403).end(); return; }
  try {
    // COOP and COEP as the web app is served (web/staticwebapp.config.json), so the multithreaded build starts too.
    response.writeHead(200, { 'Content-Type': types[extname(file)] ?? 'application/octet-stream', 'Cache-Control': 'no-store',
                              'Cross-Origin-Opener-Policy': 'same-origin', 'Cross-Origin-Embedder-Policy': 'require-corp', ...config?.globalHeaders })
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

  const key = async (key, code, keyCode, modifiers = 0) => {
    await send('Input.dispatchKeyEvent', { type: 'rawKeyDown', key, code, windowsVirtualKeyCode: keyCode, modifiers });
    await send('Input.dispatchKeyEvent', { type: 'keyUp', key, code, windowsVirtualKeyCode: keyCode, modifiers });
  };
  // Typing as key presses with text: Avalonia's hidden input reads those, not Chrome's insertText.
  const type = async text => {
    for (const ch of text) {
      const code = 'Key' + ch.toUpperCase();
      await send('Input.dispatchKeyEvent', { type: 'keyDown', key: ch, code, text: ch, unmodifiedText: ch, windowsVirtualKeyCode: ch.toUpperCase().charCodeAt(0) });
      await send('Input.dispatchKeyEvent', { type: 'keyUp', key: ch, code, windowsVirtualKeyCode: ch.toUpperCase().charCodeAt(0) });
    }
  };
  // Through the palette, as a user would: Ctrl+K, the words, Enter.
  const palette = async words => {
    await key('k', 'KeyK', 75, 2);
    await sleep(200);
    await type(words);
    await sleep(300);
    await key('Enter', 'Enter', 13);
  };

  await send('Runtime.enable');
  await send('Page.enable');
  await send('Emulation.setDeviceMetricsOverride', { width, height, deviceScaleFactor: 1, mobile: false });
  await send('Emulation.setFocusEmulationEnabled', { enabled: true }); // a headless page has no keyboard focus otherwise
  const started = waitFor('Swarf viewer: WebGL2', 240000);
  await send('Page.navigate', { url: `http://localhost:${port}/` });
  console.log(await started);
  await sleep(1000);
  await shoot('1-empty');

  await click(240, 600); // the sidebar, so the keys go to the app
  let shown = waitFor('Swarf view: showing node 11', 120000);
  // The welcome panel shows on a first run (this profile is always new), and its first button opens the bracket.
  // The first clicks after the view starts can be missed while the app finishes starting (seen in the multithreaded
  // build), so wait a little first.
  await sleep(5000);
  await click(240, 182);
  console.log(await shown);
  await shoot('2-bracket');

  // Node 8 of the graph (in Chrome, nodes are 27 px apart from y = 123): the model as it stood there.
  shown = waitFor('Swarf view: showing node 8', 60000);
  await click(200, 123 + 27 * 7);
  console.log(await shown);
  const view = [480 + (width - 480) / 2, (height - 40) / 2];
  await mouse('mouseMoved', view[0], view[1]);
  await shoot('3-node-8-hover');

  // Click what is under the cursor: the picks panel offers selectors, and the toolbar appears beside the pick.
  await click(view[0], view[1]);
  await sleep(2500);
  await shoot('4-picked');
  await key('Escape', 'Escape', 27);

  // A selector after it: the view keeps node 8's solid and marks the edges the new node selects.
  await click(240, 600);
  await palette('edges');
  await sleep(2500);
  await shoot('5-selector');

  // Orbit, then the view cube's top.
  await mouse('mousePressed', view[0], view[1], { button: 'left', buttons: 1, clickCount: 1 });
  for (let i = 1; i <= 10; i++) await mouse('mouseMoved', view[0] - i * 12, view[1] + i * 6, { button: 'left', buttons: 1 });
  await mouse('mouseReleased', view[0] - 120, view[1] + 60, { button: 'left', buttons: 0, clickCount: 1 });
  await shoot('6-orbited');
  await click(width - 12 - 55, 12 + 30);
  await sleep(600);
  await shoot('7-top');

  // Seeing inside and behind (step 8): back to the isometric corner, the bracket's last node with its tool ghosted, a
  // section with hatched caps, hidden edges dashed, the list under the cursor and a selection box.
  await click(width - 12 - 110 + 82, 12 + 82); // the top face's front-right corner: the isometric view
  await sleep(700);
  await click(200, 123 + 27 * 11);
  await sleep(2500);
  await shoot('8-tool-ghosted');
  await click(240, 600);
  await palette('section across x');
  await sleep(1500);
  await shoot('9-section');
  await click(240, 600);
  await palette('hidden edges');
  await sleep(1000);
  await shoot('10-hidden-edges');
  await mouse('mouseMoved', view[0] - 120, view[1]); // over the half the section keeps
  await key('l', 'KeyL', 76);
  await sleep(800);
  await shoot('11-list');
  await key('Escape', 'Escape', 27);
  await mouse('mousePressed', view[0] - 250, view[1] - 200, { button: 'left', buttons: 1, clickCount: 1, modifiers: 8 });
  for (let i = 1; i <= 8; i++) await mouse('mouseMoved', view[0] - 250 + i * 40, view[1] - 200 + i * 30, { button: 'left', buttons: 1, modifiers: 8 });
  await shoot('12-box');
  await mouse('mouseReleased', view[0] + 70, view[1] + 40, { button: 'left', buttons: 0, clickCount: 1, modifiers: 8 });
  await sleep(1500);
  await shoot('13-boxed');

  // The graph as a program (step 9): the hole plate example, a loop calling a function. The graph has changes, so
  // the banner asks first, and its Discard button answers it.
  const discard = [55, 130];
  await click(240, 600);
  await palette('no section');
  await click(240, 600);
  await palette('plate of holes');
  await sleep(500);
  await shoot('14-discard');
  shown = waitFor('Swarf view: showing node 6', 120000);
  await click(...discard);
  console.log(await shown);
  await sleep(1000);
  await shoot('15-hole-plate');

  // Sketching (step 10): the link example, then its outline as drawn so far (node 2) and its sketch with the hole (node 7).
  await click(240, 600);
  shown = waitFor('Swarf view: showing node 13', 120000);
  await palette('link sketched');
  await sleep(500);
  await click(...discard);
  console.log(await shown);
  await sleep(1000);
  await shoot('16-link');
  shown = waitFor('Swarf view: showing node 7', 60000);
  await click(200, 123 + 27 * 6);
  console.log(await shown);
  await sleep(500);
  await shoot('17-sketch');
  shown = waitFor('Swarf view: showing node 2', 60000);
  await click(200, 123 + 27 * 1);
  console.log(await shown);
  await sleep(500);
  await shoot('18-outline');
  shown = waitFor('Swarf view: showing node 4', 60000);
  await click(200, 123 + 27 * 3);
  console.log(await shown);
  await sleep(500);
  await shoot('19-closed');

  // Picking a sketch's face (Regions, step 10): the toolbar beside it offers Extrude.
  await click(view[0], view[1]);
  await sleep(2000);
  await shoot('20-sketch-picked');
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
