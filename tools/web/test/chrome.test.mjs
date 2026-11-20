// Tests for chrome.mjs, with a stand-in for Chrome (fake-chrome.mjs), so they take a second or two, not a real start.
// Run by CI's "Browser fallback to /basic/" job, before the scripts that use the helper:
//
//   node --test tools/web/test/
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { existsSync, mkdtempSync, readFileSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { startChrome } from '../chrome.mjs';

const fake = fileURLToPath(new URL('fake-chrome.mjs', import.meta.url));
const helper = fileURLToPath(new URL('../chrome.mjs', import.meta.url));
// The stand-in is a script run by its #! line, as /usr/bin/google-chrome is; Windows can't run one so.
const skip = process.platform === 'win32' ? 'a #! script stands in for Chrome' : false;

const scratch = mkdtempSync(join(tmpdir(), 'swarf-chrome-test-'));
process.on('exit', () => rmSync(scratch, { recursive: true, force: true }));
let n = 0;

// Starts the stand-in in the given mode; returns what startChrome gave or threw, and the stand-in's process ids.
async function start(mode, options = {}) {
  const pids = join(scratch, `pids-${++n}`);
  process.env.FAKE_CHROME = mode;
  process.env.FAKE_CHROME_PIDS = pids;
  let chrome, error;
  try { chrome = await startChrome({ chrome: fake, name: 'swarf-chrome-test', ...options }); } catch (e) { error = e; }
  return { chrome, error, pids: () => existsSync(pids) ? readFileSync(pids, 'utf8').split(' ').map(Number) : [] };
}

const alive = pid => { try { process.kill(pid, 0); return true; } catch { return false; } };
// A killed process can take a moment to be reaped.
async function assertGone(pids) {
  for (let i = 0; i < 40 && pids.some(alive); i++) await new Promise(r => setTimeout(r, 50));
  assert.deepEqual(pids.filter(alive), [], 'processes left running');
}
const profiles = () => spawnSync('ls', [tmpdir()], { encoding: 'utf8' }).stdout.split('\n').filter(f => f.startsWith('swarf-chrome-test-') && !scratch.endsWith(f));

test('the address is the one Chrome reports on its standard error, and stopping removes everything', { skip }, async () => {
  const { chrome, error, pids } = await start('report');
  assert.equal(error, undefined);
  assert.equal(chrome.browserUrl, 'ws://127.0.0.1:45678/devtools/browser/fake-id');
  assert.equal(chrome.port, 45678);
  assert.equal(chrome.pageUrl('abc'), 'ws://127.0.0.1:45678/devtools/page/abc');
  assert.ok(existsSync(chrome.profile));
  assert.match(chrome.command, /--remote-debugging-port=0/);
  const running = pids();
  assert.equal(running.length, 2);
  await chrome.stop();
  await assertGone(running);
  assert.ok(!existsSync(chrome.profile), 'profile left behind');
});

test('the address is read from DevToolsActivePort when Chrome says nothing', { skip }, async () => {
  const { chrome, error, pids } = await start('file');
  assert.equal(error, undefined);
  assert.equal(chrome.browserUrl, 'ws://127.0.0.1:45679/devtools/browser/from-file');
  const running = pids();
  await chrome.stop();
  await assertGone(running);
  assert.ok(!existsSync(chrome.profile));
});

test('a Chrome that exits at once is an error with its exit code and everything it wrote', { skip }, async () => {
  const started = Date.now();
  const { chrome, error } = await start('exit', { limitSeconds: 60 });
  assert.equal(chrome, undefined);
  assert.ok(Date.now() - started < 10_000, 'waited for the limit, not for the exit');
  assert.match(error.message, /^Chrome didn't start: it exited with code 3 after [\d.]+ s\./);
  assert.match(error.message, /Missing X server or \$DISPLAY/);
  assert.match(error.message, /The platform failed to initialize/);
  assert.match(error.message, /command: \S*fake-chrome\.mjs --headless=new --remote-debugging-port=0 --user-data-dir=/);
  assert.match(error.message, /waited: [\d.]+ s/);
  assert.deepEqual(profiles(), [], 'profile left behind');
});

test('a Chrome that never reports is an error after the limit, and is stopped', { skip }, async () => {
  const started = Date.now();
  const { chrome, error, pids } = await start('silent', { limitSeconds: 1 });
  assert.equal(chrome, undefined);
  assert.ok(Date.now() - started >= 1000);
  assert.match(error.message, /^Chrome didn't start: it didn't say where it was listening in 1 s\./);
  assert.match(error.message, /still starting/);
  await assertGone(pids());
  assert.deepEqual(profiles(), [], 'profile left behind');
});

test('a script that fails without stopping Chrome still stops it as it ends', { skip }, async () => {
  const pids = join(scratch, 'pids-script');
  const script = `import { startChrome } from ${JSON.stringify(helper)};
    await startChrome({ chrome: ${JSON.stringify(fake)}, name: 'swarf-chrome-test' });
    throw new Error('the script failed');`;
  const result = spawnSync(process.execPath, ['--input-type=module', '-e', script], {
    env: { ...process.env, FAKE_CHROME: 'report', FAKE_CHROME_PIDS: pids }, encoding: 'utf8', timeout: 20_000 });
  assert.notEqual(result.status, 0);
  assert.match(result.stderr, /the script failed/);
  await assertGone(readFileSync(pids, 'utf8').split(' ').map(Number));
  assert.deepEqual(profiles(), [], 'profile left behind');
});
