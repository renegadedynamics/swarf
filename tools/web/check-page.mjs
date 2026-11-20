// Opens a page in headless Chrome (no window), waits in real time, and reports what the page says: whether it is
// cross-origin isolated, its console messages and errors, and a screenshot. Only Node's own modules (Node 22 or later,
// for its WebSocket). Headless Chrome's own --screenshot uses virtual time, in which the .NET runtime's downloads and
// threads never finish, so this drives Chrome over its debugging protocol instead (started and stopped by chrome.mjs).
//
//   node tools/web/check-page.mjs <chrome.exe> <url> <screenshot.png> [seconds to wait, default 45]
//
// Input sent this way goes only to the headless page, never to the desktop.
import { writeFileSync } from 'node:fs';
import { startChrome, connect } from './chrome.mjs';

const [chrome, url, out, seconds = '45'] = process.argv.slice(2);
if (!chrome || !url || !out) {
  console.error('usage: node tools/web/check-page.mjs <chrome> <url> <screenshot.png> [seconds to wait, default 45]');
  process.exit(2);
}

const sleep = ms => new Promise(r => setTimeout(r, ms));
const log = [];
let browser, page;
try {
  browser = await startChrome({ chrome, name: 'swarf-check-page',
    args: ['--window-size=1440,900', '--enable-unsafe-swiftshader', '--use-angle=swiftshader', '--no-first-run'] });
  page = await connect(await browser.firstPage(), {
    onEvent: m => {
      if (m.method === 'Runtime.consoleAPICalled') log.push(`console.${m.params.type}: ` + m.params.args.map(a => a.value ?? a.description ?? '').join(' '));
      if (m.method === 'Runtime.exceptionThrown') log.push('exception: ' + (m.params.exceptionDetails.exception?.description ?? m.params.exceptionDetails.text));
      if (m.method === 'Log.entryAdded') log.push(`log.${m.params.entry.level}: ${m.params.entry.text}`);
    },
  });
  const { send } = page;

  await send('Runtime.enable'); await send('Log.enable'); await send('Page.enable');
  const started = Date.now();
  await send('Page.navigate', { url });
  // The wait is the point of this tool: it reports how the page stands after the time asked for, whatever it is doing.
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
} catch (e) {
  console.error(e.message);
  process.exitCode = 1;
} finally {
  page?.close();
  await browser?.stop();
}
