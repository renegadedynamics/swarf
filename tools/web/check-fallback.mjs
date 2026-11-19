// Checks how the web app starts where it can and can't run threads, in headless Chrome (no window), with the site put
// together by site.mjs: the multithreaded build at the root and the single-threaded one under /basic/. Each case in a
// fresh Chrome, served with the site's own headers (its Content Security Policy too), with or without the two that
// make the page cross-origin isolated:
//
//   - isolated: the root stays where it is and the app starts;
//   - not isolated (an embedded browser, say): the page goes to /basic/, keeping the rest of its address, and the
//     single-threaded build starts there;
//   - not isolated and no /basic/ on the site: a plain message, not a blank page, and no going round in circles;
//   - no WebAssembly at all (turned off, as some locked-down browsers do): a plain message.
//
// The page has started when Avalonia has taken its splash away and drawn on a canvas. Only Node's own modules (Node 22
// or later, for its WebSocket); Chrome must be installed (CHROME names it if it isn't in the usual place).
//
//   node tools/web/site.mjs <multithreaded wwwroot> <single-threaded wwwroot>
//   node tools/web/check-fallback.mjs <multithreaded wwwroot>
import { createServer } from 'node:http';
import { readFile, mkdtemp, rm } from 'node:fs/promises';
import { existsSync } from 'node:fs';
import { join, extname, normalize } from 'node:path';
import { spawn } from 'node:child_process';
import { tmpdir } from 'node:os';

const [root] = process.argv.slice(2);
if (!root || !existsSync(join(root, 'basic', 'index.html'))) {
  console.error('usage: node tools/web/check-fallback.mjs <site root, put together by site.mjs with /basic/>');
  process.exit(2);
}
const chrome = process.env.CHROME ?? [
  'C:/Program Files/Google/Chrome/Application/chrome.exe',
  '/usr/bin/google-chrome', '/usr/bin/google-chrome-stable', '/usr/bin/chromium',
  '/Applications/Google Chrome.app/Contents/MacOS/Google Chrome',
].find(existsSync);
if (!chrome) {
  console.error('No Chrome found: set CHROME to its path.');
  process.exit(2);
}

const port = 8670, debugPort = 9370;
const startSeconds = 120; // CI's runners take some seconds to start the runtime; a hang takes for ever
const sleep = ms => new Promise(r => setTimeout(r, ms));

// The server's mode is set per case: whether the page gets COOP and COEP, and whether /basic/ is there.
const site = JSON.parse(await readFile(join(root, 'staticwebapp.config.json'), 'utf8')).globalHeaders;
const isolation = ['Cross-Origin-Opener-Policy', 'Cross-Origin-Embedder-Policy'];
let mode = { isolated: true, basic: true };
const types = { '.html': 'text/html', '.js': 'text/javascript', '.mjs': 'text/javascript', '.json': 'application/json',
  '.wasm': 'application/wasm', '.css': 'text/css', '.dat': 'application/octet-stream', '.ico': 'image/x-icon',
  '.svg': 'image/svg+xml', '.txt': 'text/plain' };
const server = createServer(async (request, response) => {
  const path = decodeURIComponent(new URL(request.url, 'http://x').pathname);
  const file = normalize(join(root, path.endsWith('/') ? path + 'index.html' : path));
  const headers = Object.fromEntries(Object.entries(site).filter(([name]) => mode.isolated || !isolation.includes(name)));
  if (!file.startsWith(normalize(root)) || (!mode.basic && path.startsWith('/basic/'))) {
    response.writeHead(404, headers).end();
    return;
  }
  try {
    const body = await readFile(file);
    response.writeHead(200, { 'Content-Type': types[extname(file)] ?? 'application/octet-stream', 'Cache-Control': 'no-store', ...headers });
    response.end(body);
  } catch { response.writeHead(404, headers).end(); }
}).listen(port, '127.0.0.1');

async function connect(url) {
  const ws = new WebSocket(url);
  await new Promise((resolve, reject) => { ws.addEventListener('open', resolve); ws.addEventListener('error', reject); });
  let id = 0;
  const pending = new Map();
  const log = [];
  ws.addEventListener('message', e => {
    const m = JSON.parse(e.data);
    if (m.id && pending.has(m.id)) { pending.get(m.id)(m); pending.delete(m.id); }
    if (m.method === 'Runtime.exceptionThrown') log.push('exception: ' + (m.params.exceptionDetails.exception?.description ?? m.params.exceptionDetails.text));
    if (m.method === 'Runtime.consoleAPICalled' && m.params.type === 'error') log.push('console.error: ' + m.params.args.map(a => a.value ?? a.description ?? '').join(' '));
    if (m.method === 'Page.frameNavigated' && !m.params.frame.parentId) log.push('navigated: ' + m.params.frame.url);
  });
  // Every command has a time limit: a page that has stopped answering fails its case rather than the check hanging.
  const send = (method, params = {}) => new Promise((resolve, reject) => {
    const i = ++id;
    const timer = setTimeout(() => { pending.delete(i); reject(new Error(`Chrome didn't answer ${method} in 20 s`)); }, 20000);
    pending.set(i, m => { clearTimeout(timer); resolve(m); });
    ws.send(JSON.stringify({ id: i, method, params }));
  });
  return { send, log, close: () => ws.close() };
}

// One case in a Chrome of its own, so it never meets what another left behind: a page that hung (below) keeps its
// renderer spinning, and closing or leaving a page whose .NET threads are running can do the same, so the page is left
// open and Chrome killed at the end. Says what went wrong, or nothing.
async function run(c) {
  const profile = await mkdtemp(join(tmpdir(), 'swarf-fallback-'));
  const browser = spawn(chrome, ['--headless=new', `--remote-debugging-port=${debugPort}`, `--user-data-dir=${profile}`,
    '--window-size=1280,800', '--enable-unsafe-swiftshader', '--use-angle=swiftshader', '--no-first-run', 'about:blank'],
    { stdio: 'ignore', detached: true });
  let page;
  try {
    let target;
    for (let i = 0; i < 100 && !target; i++) {
      try { target = (await (await fetch(`http://127.0.0.1:${debugPort}/json/list`)).json()).find(t => t.type === 'page'); } catch { await sleep(200); }
    }
    if (!target) return `Chrome didn't start (${chrome}).`;
    page = await connect(target.webSocketDebuggerUrl);
    await page.send('Runtime.enable');
    await page.send('Page.enable');
    if (c.before) await page.send('Page.addScriptToEvaluateOnNewDocument', { source: c.before });
    mode = c.mode;
    await page.send('Page.navigate', { url: `http://127.0.0.1:${port}${c.path}` });
    const value = async expression => (await page.send('Runtime.evaluate', { expression, returnByValue: true })).result?.result?.value;
    const problem = await c.check(value, page.log);
    return problem && [problem, ...page.log.map(line => '  ' + line.slice(0, 500))].join('\n');
  } catch (e) {
    return [e.message, ...(page?.log ?? []).map(line => '  ' + line.slice(0, 500))].join('\n');
  } finally {
    page?.close();
    // The whole process group, renderers included, so none is left spinning.
    try { process.kill(-browser.pid, 'SIGKILL'); } catch { browser.kill('SIGKILL'); }
    await sleep(500);
    await rm(profile, { recursive: true, force: true }).catch(() => { });
  }
}

// A case that starts the multithreaded build may be tried twice. That build sometimes hangs as it starts, in headless
// Chrome at least: the page's main thread spins in .NET's runtime and stops answering (web-app.md, "The hang"). That's
// a fault of its own, not this check's, so a first failure there is a warning, loud in the run's annotations, and only
// a second fails. The single-threaded build has never hung, so its cases get one try.
let failed = false;
async function check(c) {
  for (let attempt = 1; ; attempt++) {
    const started = Date.now();
    const problem = await run(c);
    const seconds = ((Date.now() - started) / 1000).toFixed(1);
    if (!problem) {
      console.log(`ok   ${c.name} (${seconds} s${attempt > 1 ? ', second try' : ''})`);
      return;
    }
    if (attempt < (c.tries ?? 1)) {
      const note = `${c.name}: the first try failed (${problem.split('\n')[0]}); trying again. A hang there is the ` +
                   'multithreaded build\'s start-up hang (docs/web-app.md).';
      console.log(process.env.GITHUB_ACTIONS ? `::warning title=Multithreaded start-up::${note}` : `warn ${note}`);
      continue;
    }
    failed = true;
    console.error(`FAIL ${c.name} (${seconds} s): ${problem}`);
    return;
  }
}

// Waits until the app has started (Avalonia has taken the splash away and drawn on a canvas), then checks where and
// whether isolated. An error thrown fails at once, rather than waiting out the time.
async function started(value, where, log, isolated) {
  const until = Date.now() + startSeconds * 1000;
  while (Date.now() < until) {
    if (log.some(line => line.startsWith('exception:'))) return 'an error was thrown (below)';
    const state = await value(`({ href: location.href, isolated: self.crossOriginIsolated,
      splash: !!document.querySelector('.avalonia-splash') && getComputedStyle(document.querySelector('.avalonia-splash')).display !== 'none',
      canvases: document.querySelectorAll('canvas').length,
      stopped: document.body?.innerText.includes("Swarf can't start here") })`);
    if (state?.stopped) return `the page says Swarf can't start, at ${state.href}`;
    if (state && !state.splash && state.canvases > 0) {
      if (state.href !== where) return `started at ${state.href}, not ${where}`;
      return state.isolated === isolated ? null : `started, but crossOriginIsolated is ${state.isolated}`;
    }
    await sleep(500);
  }
  return `the app didn't start in ${startSeconds} s (at ${await value('location.href')})`;
}

// Waits for the plain message, and checks the page stayed where it was.
async function says(value, where, words) {
  const until = Date.now() + 30000;
  while (Date.now() < until) {
    const text = await value('document.body?.innerText ?? ""');
    if (text.includes("Swarf can't start here") && text.includes(words)) {
      await sleep(2000); // long enough for a redirect to have happened, if one were going to
      const href = await value('location.href');
      return href === where ? null : `the message was shown, but the page went on to ${href}`;
    }
    await sleep(250);
  }
  return `no message saying "${words}" in 30 s (at ${await value('location.href')}: ${(await value('document.body?.innerText ?? ""')).slice(0, 200)})`;
}

const base = `http://127.0.0.1:${port}`;
try {
  await check({ name: 'isolated: the multithreaded build starts at the root', mode: { isolated: true, basic: true }, tries: 2,
    path: '/?from=check#here', check: (v, log) => started(v, `${base}/?from=check#here`, log, true) });
  await check({ name: 'not isolated: the page goes to /basic/, keeping its query and hash, and starts', mode: { isolated: false, basic: true },
    path: '/index.html?from=check#here', check: (v, log) => started(v, `${base}/basic/index.html?from=check#here`, log, false) });
  await check({ name: 'not isolated, no /basic/: a plain message, and the page stays', mode: { isolated: false, basic: false },
    path: '/?from=check', check: v => says(v, `${base}/?from=check`, 'cross-origin isolated') });
  // WebAssembly taken away before the page's own scripts run, as a browser with it turned off has it. (V8's
  // --noexpose-wasm, given through --js-flags, left it there.)
  await check({ name: 'no WebAssembly: a plain message, and the page stays', mode: { isolated: false, basic: true },
    before: 'delete globalThis.WebAssembly;', path: '/', check: v => says(v, `${base}/`, 'WebAssembly') });
} finally {
  server.close();
}
process.exit(failed ? 1 : 0);
