// Runs the published trim probe in headless Chrome (check.sh, for --threads): .NET's multithreaded WebAssembly build
// refuses to start under Node ("doesn't support shell environments like V8 or NodeJS"), so the threaded probe is run as
// the web app is, in a cross-origin-isolated page (COOP and COEP, as tools/web/serve.mjs serves it). No window is opened
// (tools/web/chrome.mjs starts Chrome headless). Its exit code is the probe's; a probe that hangs fails after two
// minutes, and a page that isn't cross-origin isolated fails at once, as no thread could start there.
//
//   node tools/trim-check/run-browser.mjs <publish folder> [aot]
//
// Chrome is found as chrome.mjs finds it: set CHROME to its path where it isn't installed in the usual place (for
// example Playwright's "Google Chrome for Testing").
import { createServer } from 'node:http';
import { readFile, writeFile } from 'node:fs/promises';
import { join, extname, normalize, resolve } from 'node:path';
import { startChrome, connect } from '../web/chrome.mjs';

const [folder, ...probeArgs] = process.argv.slice(2);
if (!folder) {
  console.error('usage: node tools/trim-check/run-browser.mjs <publish folder> [aot]');
  process.exit(2);
}

const limit = setTimeout(() => {
  console.error('trim-probe: no answer in two minutes');
  process.exit(124);
}, 120_000);

const root = resolve(folder, 'wwwroot');
// The probe has no page of its own (it is a console program): this one starts it, as run.mjs does under Node, and puts
// its exit code where the runner reads it. Written into the publish folder, which is the check's own and thrown away.
await writeFile(join(root, 'trim-probe.html'), `<!doctype html><meta charset="utf-8"><title>trim probe</title>
<script type="module">
import { dotnet } from './_framework/dotnet.js';
const args = new URLSearchParams(location.search).getAll('arg');
try {
  window.probeExit = await dotnet.withApplicationArguments(...args).run();
} catch (e) {
  console.error('trim-probe: the runtime failed: ' + (e?.stack ?? e));
  window.probeExit = 125;
}
</script>`);

const types = { '.html': 'text/html', '.js': 'text/javascript', '.mjs': 'text/javascript', '.wasm': 'application/wasm',
  '.json': 'application/json', '.dat': 'application/octet-stream' };
const server = createServer(async (req, res) => {
  const path = decodeURIComponent(new URL(req.url, 'http://x').pathname);
  const file = normalize(join(root, path));
  if (!file.startsWith(root)) { res.writeHead(403).end(); return; }
  try {
    const body = await readFile(file);
    res.writeHead(200, {
      'Content-Type': types[extname(file)] ?? 'application/octet-stream', 'Cache-Control': 'no-store',
      'Cross-Origin-Opener-Policy': 'same-origin', 'Cross-Origin-Embedder-Policy': 'require-corp',
    });
    res.end(body);
  } catch { res.writeHead(404).end(); }
});
await new Promise(r => server.listen(0, '127.0.0.1', r));
const url = `http://127.0.0.1:${server.address().port}/trim-probe.html?${probeArgs.map(a => `arg=${encodeURIComponent(a)}`).join('&')}`;

let browser, page, code = 1;
try {
  browser = await startChrome({ name: 'swarf-trim-probe', args: ['--no-first-run'] });
  // The probe's lines, from the page and from the runtime's workers (in the threaded build the program runs off the
  // page's own thread), each said once and in order.
  const said = m => {
    if (m.method === 'Runtime.consoleAPICalled') {
      const text = m.params.args.map(a => a.value ?? a.description ?? '').join(' ');
      (m.params.type === 'error' ? console.error : console.log)(text);
    } else if (m.method === 'Runtime.exceptionThrown') {
      console.error('exception: ' + (m.params.exceptionDetails.exception?.description ?? m.params.exceptionDetails.text));
    }
  };
  let sessions;
  page = await connect(await browser.firstPage(), {
    onEvent: m => {
      said(m);
      // A worker attached (flattened into this connection): let it run, and hear its console.
      if (m.method === 'Target.attachedToTarget') sessions?.(m.params.sessionId);
    },
  });
  const { send } = page;
  sessions = async id => {
    await send('Runtime.enable', {}, 30, id).catch(() => {});
    await send('Runtime.runIfWaitingForDebugger', {}, 30, id).catch(() => {});
  };
  await send('Runtime.enable');
  await send('Target.setAutoAttach', { autoAttach: true, waitForDebuggerOnStart: true, flatten: true });
  await send('Page.enable');
  await send('Page.navigate', { url });

  const evalJs = async expr => (await send('Runtime.evaluate', { expression: expr, returnByValue: true })).result?.result?.value;
  for (;;) {
    await new Promise(r => setTimeout(r, 250));
    if (await evalJs('document.readyState') === 'complete' && await evalJs('self.crossOriginIsolated') === false) {
      console.error('trim-probe: the page isn\'t cross-origin isolated, so the threaded build can\'t start in it');
      code = 126;
      break;
    }
    const exit = await evalJs('window.probeExit');
    if (typeof exit === 'number') { code = exit; break; }
  }
} catch (e) {
  console.error(`trim-probe: ${e.message}`);
  code = 1;
} finally {
  clearTimeout(limit);
  page?.close();
  await browser?.stop();
  server.close();
}
process.exit(code);
