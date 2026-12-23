// Finds, starts and stops headless Chrome for the scripts that drive it (guide-screens, check-fallback, check-page,
// browser-screenshots, show-screenshots), and talks to it over its debugging protocol. Only Node's own modules (Node 22
// or later, for its WebSocket).
//
// Why one place: each script had its own copy of a start-up that fixed the debugging port, threw Chrome's output away
// and polled for about 20 seconds, and one CI run failed with nothing but "Chrome didn't start" (pull request #157).
// So here:
//
//   - Chrome picks a free debugging port itself (--remote-debugging-port=0) and says which, on its standard error
//     ("DevTools listening on ws://...") and in DevToolsActivePort in its profile folder: two runs can't collide, and
//     the wait is for that report, not for a guess at how long a start takes.
//   - The limit is generous (two minutes), as a busy runner can take most of 20 seconds to start Chrome, and the wait
//     ends at once if Chrome exits.
//   - A failure says why: the exit code if Chrome exited, everything it wrote, the command, and how long was waited.
//   - Chrome (its whole process group: renderers, GPU process, crash handlers) and its throwaway profile are removed
//     on success, on failure, on an uncaught error and on Ctrl+C or SIGTERM, so none is left running a core flat out.
import { spawn, spawnSync } from 'node:child_process';
import { existsSync, mkdtempSync, rmSync } from 'node:fs';
import { readFile, rm } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { join } from 'node:path';

const candidates = [
  'C:/Program Files/Google/Chrome/Application/chrome.exe',
  '/usr/bin/google-chrome', '/usr/bin/google-chrome-stable', '/usr/bin/chromium',
  '/Applications/Google Chrome.app/Contents/MacOS/Google Chrome',
];

/** CHROME if set, or Chrome where it's usually installed; throws, saying how to name it, if there's none. */
export function findChrome() {
  const chrome = process.env.CHROME || candidates.find(existsSync);
  if (!chrome) throw new Error(`No Chrome found (looked in ${candidates.join(', ')}): set CHROME to its path.`);
  return chrome;
}

// Every Chrome started and not yet stopped, so an exit or a signal can stop them all.
const live = new Set();
let handlersInstalled = false;

function installHandlers() {
  if (handlersInstalled) return;
  handlersInstalled = true;
  // 'exit' runs on a normal end, on process.exit and on an uncaught error; only synchronous work happens there.
  process.on('exit', () => { for (const c of live) c.stopNow(); });
  // A signal's default is to end Node without 'exit', leaving Chrome behind (it's in a process group of its own, so the
  // terminal's Ctrl+C doesn't reach it): stop Chrome, then end as the signal would have.
  for (const [signal, code] of [['SIGINT', 130], ['SIGTERM', 143], ['SIGHUP', 129]]) {
    process.on(signal, () => {
      for (const c of live) c.stopNow();
      process.exit(code);
    });
  }
}

const quote = s => /^[\w@%+=:,./-]+$/.test(s) ? s : `'${s.replaceAll("'", "'\\''")}'`;

/**
 * Starts headless Chrome with a fresh profile and waits until it says where its debugging protocol listens.
 *
 * options.chrome: the program (findChrome() if not given). options.args: flags beyond --headless=new, the port and
 * the profile. options.limitSeconds: how long to wait for Chrome to report (120). options.name: the profile folder's
 * prefix, so a left-over one says what made it.
 *
 * Returns { browserUrl, port, pid, profile, command, output(), firstPage(), pageUrl(targetId), stop() }; throws an
 * Error saying why if Chrome doesn't report in time, exits, or can't be run, having cleaned up.
 */
export async function startChrome(options = {}) {
  const chrome = options.chrome ?? findChrome();
  const limitSeconds = options.limitSeconds ?? 120;
  const profile = mkdtempSync(join(tmpdir(), `${options.name ?? 'swarf-chrome'}-`));
  const args = ['--headless=new', '--remote-debugging-port=0', `--user-data-dir=${profile}`, ...(options.args ?? []),
    'about:blank'];
  const command = [chrome, ...args].map(quote).join(' ');
  const started = Date.now();
  const seconds = () => ((Date.now() - started) / 1000).toFixed(1);

  installHandlers();
  // A process group of its own (POSIX), so stopping it stops every process it started, and the shell wrapper's helpers
  // (/usr/bin/google-chrome is a script) with them. Output is read for as long as Chrome runs: a pipe nobody reads
  // fills and stalls the writer.
  const child = spawn(chrome, args, { stdio: ['ignore', 'pipe', 'pipe'], detached: process.platform !== 'win32', windowsHide: true });
  let stderr = '', stdout = '';
  const keep = (text, chunk) => (text + chunk).slice(-1_000_000); // the last megabyte; a start-up writes a few lines
  child.stderr.setEncoding('utf8');
  child.stdout.setEncoding('utf8');
  child.stdout.on('data', chunk => { stdout = keep(stdout, chunk); });

  let exited = null; // { code, signal } once Chrome has gone
  const exit = new Promise(resolve => child.once('exit', (code, signal) => { exited = { code, signal }; resolve(); }));

  let stopping = null;
  const handle = {
    pid: child.pid, profile, command,
    output: () => ({ stderr, stdout }),
    // Synchronous, for 'exit' and signals: kill the group, remove the profile as far as can be done at once.
    stopNow() {
      live.delete(handle);
      kill(child);
      try { rmSync(profile, { recursive: true, force: true, maxRetries: 3 }); } catch { /* best effort while exiting */ }
    },
    // Kill the group, wait until Chrome has gone, then remove the profile. Safe to call more than once.
    stop() {
      stopping ??= (async () => {
        live.delete(handle);
        kill(child);
        const gone = await Promise.race([exit.then(() => true), delay(10_000, { unref: true }).then(() => false)]);
        if (!gone) console.error(`warning: Chrome (pid ${child.pid}) hadn't exited 10 s after it was killed.`);
        await rm(profile, { recursive: true, force: true, maxRetries: 5, retryDelay: 200 }).catch(e =>
          console.error(`warning: couldn't remove Chrome's profile ${profile}: ${e.message}`));
      })();
      return stopping;
    },
  };
  live.add(handle);

  // Whichever comes first: Chrome's report, Chrome's exit, a failure to run it at all, or the limit.
  let settled = false, timer;
  const reported = new Promise((resolve, reject) => {
    // Chrome's own report, on its standard error.
    let lines = '';
    child.stderr.on('data', chunk => {
      stderr = keep(stderr, chunk);
      if (settled) return;
      lines += chunk;
      const m = /DevTools listening on (ws:\/\/\S+)/.exec(lines);
      if (m) resolve(m[1]);
    });
    // The same report, in the profile, in case standard error is going elsewhere: the port, then the browser's path.
    const file = join(profile, 'DevToolsActivePort');
    (async () => {
      while (!settled) {
        const text = await readFile(file, 'utf8').catch(() => '');
        const [port, path] = text.split(/\r?\n/);
        if (/^\d+$/.test(port) && path?.startsWith('/devtools/browser/')) { resolve(`ws://127.0.0.1:${port}${path}`); return; }
        await delay(100);
      }
    })();
    child.once('error', e => reject(new Error(`it couldn't be run: ${e.message}`)));
    exit.then(() => reject(new Error(`it exited${exited.code !== null ? ` with code ${exited.code}` : ` on ${exited.signal}`} after ${seconds()} s`)));
    timer = setTimeout(() => reject(new Error(`it didn't say where it was listening in ${limitSeconds} s`)), limitSeconds * 1000);
  }).finally(() => { settled = true; clearTimeout(timer); });

  // A running Chrome doesn't keep Node alive by itself: a script that ends, or fails, without stopping it still ends,
  // and 'exit' (above) stops Chrome then.
  child.unref();
  child.stdout.unref();
  child.stderr.unref();

  let browserUrl;
  try {
    browserUrl = await reported;
  } catch (e) {
    const waited = seconds();
    // Give a dying Chrome a moment to finish writing why, then stop it before saying so.
    await Promise.race([exit, delay(500)]);
    await handle.stop();
    throw new Error([
      `Chrome didn't start: ${e.message}.`,
      `  waited: ${waited} s`,
      `  command: ${command}`,
      `  standard error${stderr ? ':' : ': (nothing)'}`,
      ...indent(stderr),
      ...(stdout ? ['  standard output:', ...indent(stdout)] : []),
    ].join('\n'));
  }

  const address = new URL(browserUrl);
  const port = Number(address.port);
  const pageUrl = targetId => `ws://${address.host}/devtools/page/${targetId}`;
  return Object.assign(handle, {
    browserUrl, port, pageUrl,
    // The page Chrome opened (about:blank), as soon as it exists: Chrome can report before it has made it.
    async firstPage(seconds = 30) {
      let found;
      const page = new Promise(resolve => { found = resolve; });
      const browser = await connect(browserUrl, {
        onEvent: m => { if (m.method === 'Target.targetCreated' && m.params.targetInfo.type === 'page') found(m.params.targetInfo.targetId); },
      });
      try {
        await browser.send('Target.setDiscoverTargets', { discover: true }); // reports the targets already there too
        let timer;
        const id = await Promise.race([page, new Promise((_, reject) => {
          timer = setTimeout(() => reject(new Error(`Chrome started but opened no page in ${seconds} s`)), seconds * 1000);
        })]).finally(() => clearTimeout(timer));
        return pageUrl(id);
      } finally {
        browser.close();
      }
    },
  });
}

/**
 * A connection over Chrome's debugging protocol, to the browser or to one page. onEvent gets every message that isn't
 * an answer. send(method, params, seconds, sessionId) rejects if Chrome doesn't answer in that many seconds (60 unless the
 * connection's own commandSeconds says otherwise), or if the connection closes first: a page that has stopped
 * answering fails loudly rather than hanging the script. sessionId, where given, sends to a target attached to this
 * one (Target.setAutoAttach with flatten, as for a page's workers); its events come to onEvent with their sessionId.
 */
export async function connect(url, { onEvent, commandSeconds = 60 } = {}) {
  const ws = new WebSocket(url);
  await new Promise((resolve, reject) => {
    ws.addEventListener('open', resolve, { once: true });
    ws.addEventListener('error', () => reject(new Error(`couldn't connect to Chrome at ${url}`)), { once: true });
  });
  let id = 0;
  const pending = new Map();
  let closed = false;
  ws.addEventListener('message', e => {
    const m = JSON.parse(e.data);
    if (m.id && pending.has(m.id)) { pending.get(m.id).resolve(m); pending.delete(m.id); return; }
    onEvent?.(m);
  });
  ws.addEventListener('close', () => {
    closed = true;
    for (const p of pending.values()) p.reject(new Error(`Chrome closed the connection before answering ${p.method}`));
    pending.clear();
  });
  const send = (method, params = {}, seconds = commandSeconds, sessionId = undefined) => new Promise((resolve, reject) => {
    if (closed) { reject(new Error(`Chrome's connection is closed (sending ${method})`)); return; }
    const i = ++id;
    const timer = setTimeout(() => { pending.delete(i); reject(new Error(`Chrome didn't answer ${method} in ${seconds} s`)); }, seconds * 1000);
    pending.set(i, { method, resolve: m => { clearTimeout(timer); resolve(m); }, reject: e => { clearTimeout(timer); reject(e); } });
    ws.send(JSON.stringify(sessionId ? { id: i, method, params, sessionId } : { id: i, method, params }));
  });
  return { send, close: () => ws.close() };
}

// The whole group even when Chrome itself has already gone: what it started (renderers, crash handlers) can outlive it.
function kill(child) {
  if (!child.pid) return;
  if (process.platform === 'win32') {
    if (child.exitCode === null && child.signalCode === null) {
      spawnSync('taskkill', ['/pid', String(child.pid), '/T', '/F'], { stdio: 'ignore', windowsHide: true });
    }
    return;
  }
  try { process.kill(-child.pid, 'SIGKILL'); } catch { try { child.kill('SIGKILL'); } catch { /* already gone */ } }
}

// unref: a limit that doesn't, by itself, keep Node running once everything else is done.
const delay = (ms, { unref = false } = {}) => new Promise(r => { const t = setTimeout(r, ms); if (unref) t.unref(); });
const indent = text => text.trimEnd().split('\n').filter(l => l !== '').map(l => '    ' + l);
