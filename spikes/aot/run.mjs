// The AOT spike's browser runs (docs/spikes/browser-aot.md), in headless Chrome, no window.
//
//   node spikes/aot/run.mjs bench   <wwwroot> <out.txt> [warm runs]   the workload (?bench=N), its lines to out.txt
//   node spikes/aot/run.mjs startup <wwwroot> <out.txt> [rounds]      navigation to the first frame: cold, warm, slow
//   node spikes/aot/run.mjs site    <wwwroot> <out.txt>               a put-together site served without isolation
//
// Served as the web app is: Brotli where the browser takes it, COOP and COEP (unless "site"), and fingerprinted files
// cached (index.html never), so a second visit is a warm one. CHROME names Chrome.
import { createServer } from 'node:http';
import { readFile, writeFile, mkdtemp, stat } from 'node:fs/promises';
import { appendFileSync } from 'node:fs';
import { join, extname, normalize } from 'node:path';
import { spawn } from 'node:child_process';
import { tmpdir } from 'node:os';

const [mode, root, out, arg] = process.argv.slice(2);
const chrome = process.env.CHROME;
const port = 8700 + Math.floor(Math.random() * 200), debugPort = 9500 + Math.floor(Math.random() * 200);
const isolate = mode !== 'site';
const types = { '.html': 'text/html', '.js': 'text/javascript', '.mjs': 'text/javascript', '.json': 'application/json',
  '.wasm': 'application/wasm', '.css': 'text/css', '.dat': 'application/octet-stream', '.ico': 'image/x-icon',
  '.png': 'image/png', '.svg': 'image/svg+xml', '.webcil': 'application/octet-stream' };
let served = 0;
const siteHeaders = await readFile(join(root, 'staticwebapp.config.json'), 'utf8').then(t => JSON.parse(t).globalHeaders, () => null);
const server = createServer(async (request, response) => {
  const path = decodeURIComponent(new URL(request.url, 'http://x').pathname);
  let file = normalize(join(root, path.endsWith('/') ? path + 'index.html' : path));
  if (!file.startsWith(normalize(root))) { response.writeHead(403).end(); return; }
  const headers = { 'Content-Type': types[extname(file)] ?? 'application/octet-stream',
    'Cache-Control': extname(file) === '.html' ? 'no-cache' : 'max-age=3600' };
  if (isolate) Object.assign(headers, { 'Cross-Origin-Opener-Policy': 'same-origin', 'Cross-Origin-Embedder-Policy': 'require-corp' });
  // A put-together site: its own headers (the Content Security Policy), less COOP and COEP for "site".
  if (siteHeaders) {
    for (const [k, v] of Object.entries(siteHeaders)) if (isolate || !k.startsWith('Cross-Origin')) headers[k] = v;
  }
  try {
    if ((request.headers['accept-encoding'] ?? '').includes('br') && await stat(file + '.br').then(() => true, () => false)) {
      file += '.br';
      headers['Content-Encoding'] = 'br';
    }
    const body = await readFile(file);
    served += body.length;
    response.writeHead(200, headers).end(body);
  } catch { response.writeHead(404).end(); }
}).listen(port, '127.0.0.1');

const sleep = ms => new Promise(r => setTimeout(r, ms));
const lines = [];
const log = s => { lines.push(s); console.log(s); appendFileSync(out + '.live', s + '\n'); };

async function browser() {
  const profile = await mkdtemp(join(tmpdir(), 'swarf-aot-'));
  const proc = spawn(chrome, ['--headless=new', `--remote-debugging-port=${debugPort}`, `--user-data-dir=${profile}`,
    '--window-size=1280,800', '--enable-unsafe-swiftshader', '--use-angle=swiftshader', '--no-first-run',
    '--disable-background-timer-throttling', '--disable-renderer-backgrounding', 'about:blank'], { stdio: 'ignore' });
  let target;
  for (let i = 0; i < 100 && !target; i++) {
    await sleep(100);
    try { target = (await (await fetch(`http://127.0.0.1:${debugPort}/json/list`)).json()).find(t => t.type === 'page'); } catch { }
  }
  const ws = new WebSocket(target.webSocketDebuggerUrl);
  await new Promise((resolve, reject) => { ws.onopen = resolve; ws.onerror = reject; });
  let id = 0;
  const pending = new Map(), listeners = new Set();
  ws.onmessage = e => {
    const m = JSON.parse(e.data);
    if (m.id && pending.has(m.id)) { pending.get(m.id)(m); pending.delete(m.id); }
    if (m.method === 'Runtime.consoleAPICalled') {
      const line = m.params.args.map(a => a.value ?? a.description ?? '').join(' ');
      for (const l of listeners) l(line);
    }
    if (m.method === 'Runtime.exceptionThrown') {
      const d = m.params.exceptionDetails;
      for (const l of listeners) l('EXCEPTION ' + (d.exception?.description ?? d.text));
    }
  };
  // Every call times out: a page whose main thread is stuck may never answer.
  const send = (method, params = {}) => Promise.race([
    new Promise(r => { const i = ++id; pending.set(i, r); ws.send(JSON.stringify({ id: i, method, params })); }),
    sleep(60000).then(() => { throw new Error(`${method} not answered in 60 s`); })]);
  await send('Runtime.enable');
  await send('Page.enable');
  await send('Network.enable');
  const waitFor = (test, ms) => new Promise((resolve, reject) => {
    const timer = setTimeout(() => { listeners.delete(l); reject(new Error('timed out')); }, ms);
    const l = line => { if (test(line)) { clearTimeout(timer); listeners.delete(l); resolve(line); } };
    listeners.add(l);
  });
  return { send, waitFor, listeners, close: () => { ws.close(); proc.kill(); } };
}

try {
  const b = await browser();
  const errors = [];
  b.listeners.add(line => { if (/EXCEPTION|error|Error|failed|Failed|abort/.test(line) && !line.startsWith('bench ')) errors.push(line); });
  if (mode === 'bench') {
    b.listeners.add(line => { if (line.startsWith('bench')) log(line); });
    await b.send('Page.navigate', { url: `http://127.0.0.1:${port}/?bench=${arg ?? 5}` });
    await b.waitFor(l => l.startsWith('bench-done') || l.startsWith('bench-failed') || l.startsWith('EXCEPTION'), 1800000);
  } else if (mode === 'startup') {
    const rounds = Number(arg ?? 3);
    const visit = async label => {
      served = 0;
      const ready = b.waitFor(l => l.startsWith('swarf-ready') || l.startsWith('EXCEPTION'), 60000);
      await b.send('Page.navigate', { url: `http://127.0.0.1:${port}/` });
      // A start that doesn't finish in a minute is recorded, not waited on for ever.
      const recent = [];
      const keep = l => { recent.push(l); if (recent.length > 8) recent.shift(); };
      b.listeners.add(keep);
      const line = await ready.catch(() => 'HUNG (no frame within 60 s); last lines: ' + recent.join(' | '));
      b.listeners.delete(keep);
      log(`${label} ${line} served=${served}`);
      await sleep(1500);
    };
    for (let r = 0; r < rounds; r++) {
      await b.send('Network.clearBrowserCache');
      await b.send('Network.emulateNetworkConditions', { offline: false, latency: 0, downloadThroughput: -1, uploadThroughput: -1 });
      await visit('cold');
      await visit('warm');
      await b.send('Network.clearBrowserCache');
      // A modest home connection: 20 Mbit/s down, 40 ms round trip.
      await b.send('Network.emulateNetworkConditions', { offline: false, latency: 40, downloadThroughput: 2_500_000, uploadThroughput: 1_000_000 });
      await visit('cold-20mbit');
    }
  } else if (mode === 'site') {
    // No COOP and COEP: the multithreaded build can't start, so main.js should send the page to /basic/.
    // An exception on the way is expected (the multithreaded runtime refusing); the frame from /basic/ is what counts.
    const ready = b.waitFor(l => l.startsWith('swarf-ready'), 60000).catch(() => 'no frame within 60 s');
    await b.send('Page.navigate', { url: `http://127.0.0.1:${port}/` });
    log('site ' + await ready);
    const r = await b.send('Runtime.evaluate', { expression: 'location.href + " isolated=" + crossOriginIsolated' });
    log('at ' + r.result.result.value);
  }
  if (errors.length) log('errors: ' + errors.slice(0, 20).join(' | '));
  b.close();
} catch (e) {
  log('run-failed ' + e.message);
}
await writeFile(out, lines.join('\n') + '\n');
server.close();
process.exit(0);
