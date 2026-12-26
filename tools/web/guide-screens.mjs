// The user guide's screenshots (docs/user-guide.md): opens each of the app's documentation scenes (DocScenes, in the
// App project) in the browser build, in headless Chrome, and saves a picture of the page when the scene says it's ready.
// The browser build draws the 3D view too (WebGL in software), so the pictures show the whole app, as a maker sees it.
// Only Node's own modules (Node 22 or later); Chrome must be installed (CHROME names it if it isn't in the usual place),
// and is started and stopped by chrome.mjs.
//
// Several scenes at once, each in a window of its own: a scene keeps one core busy (the single-threaded build, and
// WebGL in software), and one at a time took about six minutes on CI's four cores. SCREEN_WORKERS sets how many (four,
// or fewer on a smaller machine). Windows, not tabs: Chrome stops drawing a background tab, and a scene waits on frames.
//
//   dotnet publish src/Kerf.Swarf.Browser -c Release -o artifacts/guide-browser
//   node tools/web/guide-screens.mjs artifacts/guide-browser/wwwroot site/src/assets/generated/screens window palette ...
//   node tools/web/guide-screens.mjs <wwwroot> <output folder> --from site/src/scenes.json   (every scene there is)
import { createServer } from 'node:http';
import { readFile, writeFile, mkdir } from 'node:fs/promises';
import { join, extname, normalize } from 'node:path';
import { availableParallelism } from 'node:os';
import { findChrome, startChrome, connect } from './chrome.mjs';

const [root, out, ...rest] = process.argv.slice(2);
const scenes = rest[0] === '--from' ? JSON.parse(await readFile(rest[1], 'utf8')) : rest;
if (!root || !out || scenes.length === 0) {
  console.error('usage: node tools/web/guide-screens.mjs <wwwroot> <output folder> <scene> [scene...]');
  process.exit(2);
}

const width = 1280, height = 800;
const workers = Math.max(1, Math.min(Number(process.env.SCREEN_WORKERS) || Math.min(4, availableParallelism()), scenes.length));
let chrome;
try { chrome = findChrome(); } catch (e) { console.error(e.message); process.exit(2); }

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
      'Cross-Origin-Opener-Policy': 'same-origin', 'Cross-Origin-Embedder-Policy': 'require-corp',
      // A site put together by site.mjs keeps only these copies of its big files (web/staticwebapp.config.json).
      ...(extname(file) === '.br' ? { 'Content-Encoding': 'br' } : {}) });
    response.end(body);
  } catch { response.writeHead(404).end(); }
});
// A port the system picks, so two runs on one machine can't collide.
await new Promise(resolve => server.listen(0, '127.0.0.1', resolve));
const port = server.address().port;

const sleep = ms => new Promise(r => setTimeout(r, ms));
let failed = false;

// A DevTools connection to one page, whose console lines go to the listeners.
async function connectPage(url) {
  const listeners = new Set();
  const page = await connect(url, {
    onEvent: m => {
      if (m.method !== 'Runtime.consoleAPICalled') return;
      const line = m.params.args.map(a => a.value ?? a.description ?? '').join(' ');
      for (const l of listeners) l(line);
    },
  });
  return { ...page, listeners };
}

// Resolves once the page has drawn this many frames since it was asked.
const frames = n => `new Promise(done => { let left = ${n}; const next = () => --left > 0 ? requestAnimationFrame(next) : done(); requestAnimationFrame(next); })`;

// One page takes scenes from the queue until it's empty.
async function work(page, queue) {
  await page.send('Runtime.enable');
  await page.send('Page.enable');
  await page.send('Emulation.setDeviceMetricsOverride', { width, height, deviceScaleFactor: 1, mobile: false });
  await page.send('Emulation.setFocusEmulationEnabled', { enabled: true });
  for (let scene = queue.shift(); scene !== undefined; scene = queue.shift()) {
    const started = Date.now();
    let listen;
    const ready = new Promise((resolve, reject) => {
      const timer = setTimeout(() => { page.listeners.delete(listen); reject(new Error(`the scene didn't say it was ready in 180 s`)); }, 180000);
      listen = line => {
        if (line === `Swarf docs: ready ${scene}`) { clearTimeout(timer); page.listeners.delete(listen); resolve(); }
        else if (line.startsWith('Swarf docs: no scene') || line.startsWith(`Swarf docs: failed ${scene}:`)) {
          clearTimeout(timer); page.listeners.delete(listen); reject(new Error(line));
        }
      };
      page.listeners.add(listen);
    });
    await page.send('Page.navigate', { url: `http://127.0.0.1:${port}/?scene=${encodeURIComponent(scene)}` });
    try {
      await ready;
      // The view draws what it was given in its next frames. 1.5 s is a good many frames on an idle machine; on a busy
      // one it may be only a few, so the picture waits for both (taken no sooner than it always was).
      await Promise.all([sleep(1500), page.send('Runtime.evaluate', { expression: frames(5), awaitPromise: true })]);
      const shot = await page.send('Page.captureScreenshot', { format: 'png' });
      if (!shot.result?.data) throw new Error(`no screenshot: ${JSON.stringify(shot.error ?? shot)}`);
      await writeFile(join(out, `${scene}.png`), Buffer.from(shot.result.data, 'base64'));
      console.log(`${scene}: ${((Date.now() - started) / 1000).toFixed(1)} s`);
    } catch (e) {
      console.error(`${scene}: ${e.message}`);
      failed = true;
    }
  }
}

let browser;
try {
  browser = await startChrome({ chrome, name: 'swarf-guide', args: [`--window-size=${width},${height}`,
    '--enable-unsafe-swiftshader', '--use-angle=swiftshader', '--no-first-run', '--hide-scrollbars',
    '--disable-background-timer-throttling', '--disable-backgrounding-occluded-windows', '--disable-renderer-backgrounding'] });
  const browserSession = await connect(browser.browserUrl);
  const pages = [];
  for (let i = 0; i < workers; i++) {
    const created = await browserSession.send('Target.createTarget', { url: 'about:blank', newWindow: true });
    if (!created.result?.targetId) throw new Error(`Chrome wouldn't open a window: ${JSON.stringify(created.error ?? created)}`);
    pages.push(await connectPage(browser.pageUrl(created.result.targetId)));
  }
  const started = Date.now();
  const queue = [...scenes];
  await Promise.all(pages.map(page => work(page, queue)));
  console.log(`${scenes.length} scenes in ${((Date.now() - started) / 1000).toFixed(0)} s, ${workers} at a time.`);
  for (const page of pages) page.close();
  browserSession.close();
} finally {
  await browser?.stop();
  server.close();
}
process.exit(failed ? 1 : 0);
