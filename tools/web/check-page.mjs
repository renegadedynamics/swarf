// Opens a page in headless Chrome (no window), waits in real time, and reports what the page says: whether it is
// cross-origin isolated, its console messages and errors, and a screenshot. Only Node's own modules (Node 22 or later,
// for its WebSocket). Headless Chrome's own --screenshot uses virtual time, in which the .NET runtime's downloads and
// threads never finish, so this drives Chrome over its debugging protocol instead.
//
//   node tools/web/check-page.mjs <chrome.exe> <url> <screenshot.png> [seconds to wait, default 45]
//
// Input sent this way goes only to the headless page, never to the desktop.
import { spawn } from 'node:child_process';
import { writeFileSync, mkdtempSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';

const [chrome, url, out, seconds = '45'] = process.argv.slice(2);
const profile = mkdtempSync(join(tmpdir(), 'cdp-'));
const port = 9333;
const proc = spawn(chrome, [
  '--headless=new', `--remote-debugging-port=${port}`, `--user-data-dir=${profile}`, '--window-size=1440,900',
  '--enable-unsafe-swiftshader', '--use-angle=swiftshader', '--no-first-run', 'about:blank',
], { stdio: 'ignore' });

const sleep = ms => new Promise(r => setTimeout(r, ms));
let targets;
for (let i = 0; i < 50; i++) {
  try { targets = await (await fetch(`http://127.0.0.1:${port}/json`)).json(); break; } catch { await sleep(200); }
}
const page = targets.find(t => t.type === 'page');
const ws = new WebSocket(page.webSocketDebuggerUrl);
await new Promise(r => ws.addEventListener('open', r));
let id = 0;
const pending = new Map();
const log = [];
ws.addEventListener('message', e => {
  const m = JSON.parse(e.data);
  if (m.id && pending.has(m.id)) { pending.get(m.id)(m); pending.delete(m.id); }
  if (m.method === 'Runtime.consoleAPICalled') log.push(`console.${m.params.type}: ` + m.params.args.map(a => a.value ?? a.description ?? '').join(' '));
  if (m.method === 'Runtime.exceptionThrown') log.push('exception: ' + (m.params.exceptionDetails.exception?.description ?? m.params.exceptionDetails.text));
  if (m.method === 'Log.entryAdded') log.push(`log.${m.params.entry.level}: ${m.params.entry.text}`);
});
const send = (method, params = {}) => new Promise(r => { const i = ++id; pending.set(i, r); ws.send(JSON.stringify({ id: i, method, params })); });

await send('Runtime.enable'); await send('Log.enable'); await send('Page.enable');
const started = Date.now();
await send('Page.navigate', { url });
await sleep(Number(seconds) * 1000);
const evalJs = async expr => (await send('Runtime.evaluate', { expression: expr, returnByValue: true })).result?.result?.value;
console.log('seconds waited:', ((Date.now() - started) / 1000).toFixed(0));
console.log('crossOriginIsolated:', await evalJs('self.crossOriginIsolated'));
console.log('splash still shown:', await evalJs("!!document.querySelector('.avalonia-splash') && getComputedStyle(document.querySelector('.avalonia-splash')).display !== 'none'"));
console.log('canvases:', await evalJs("document.querySelectorAll('canvas').length"));
const shot = await send('Page.captureScreenshot', { format: 'png' });
writeFileSync(out, Buffer.from(shot.result.data, 'base64'));
console.log('--- console and errors ---');
for (const l of log.slice(0, 40)) console.log(l.slice(0, 3000));
ws.close(); proc.kill();
process.exit(0);
