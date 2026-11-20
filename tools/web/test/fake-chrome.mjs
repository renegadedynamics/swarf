#!/usr/bin/env node
// A stand-in for Chrome, for chrome.test.mjs: takes Chrome's flags and behaves as FAKE_CHROME says, so the helper's
// waiting, reporting and cleaning up can be tested without a real Chrome or a real two-minute wait.
//
//   report      says "DevTools listening on ws://..." on standard error, as Chrome does, and stays running
//   file        writes DevToolsActivePort in its profile instead, saying nothing, and stays running
//   exit        writes a few lines to standard error and exits with code 3 at once
//   silent      stays running and never reports
//
// Each that stays running starts a child that also stays (as Chrome's renderers do), and writes both their process
// ids to FAKE_CHROME_PIDS, so the test can check that stopping Chrome stops everything it started.
import { spawn } from 'node:child_process';
import { writeFileSync } from 'node:fs';
import { join } from 'node:path';

const mode = process.env.FAKE_CHROME;
const profile = process.argv.find(a => a.startsWith('--user-data-dir='))?.slice('--user-data-dir='.length);
const keepAlive = () => setInterval(() => { }, 1000);

if (mode === 'exit') {
  process.stderr.write('[0101/000000.000000:ERROR:fake_chrome.cc(1)] Missing X server or $DISPLAY\n');
  process.stderr.write('[0101/000000.000000:ERROR:fake_chrome.cc(2)] The platform failed to initialize.  Exiting.\n');
  process.exit(3);
}

const helper = spawn(process.execPath, ['-e', 'setInterval(() => {}, 1000)'], { stdio: 'ignore' });
if (process.env.FAKE_CHROME_PIDS) writeFileSync(process.env.FAKE_CHROME_PIDS, `${process.pid} ${helper.pid}`);
keepAlive();

if (mode === 'report') {
  process.stderr.write('[0101/000000.000000:WARNING:fake_chrome.cc(3)] a line before the one that matters\n');
  setTimeout(() => process.stderr.write('\nDevTools listening on ws://127.0.0.1:45678/devtools/browser/fake-id\n'), 200);
} else if (mode === 'file') {
  setTimeout(() => writeFileSync(join(profile, 'DevToolsActivePort'), '45679\n/devtools/browser/from-file'), 200);
} else if (mode === 'silent') {
  process.stderr.write('[0101/000000.000000:WARNING:fake_chrome.cc(4)] still starting\n');
} else {
  process.stderr.write(`fake-chrome: unknown FAKE_CHROME ${mode}\n`);
  process.exit(2);
}
