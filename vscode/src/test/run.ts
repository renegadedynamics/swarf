// Runs the extension's tests inside VS Code (docs/vscode-extension.md, part 3), downloading a VS Code to run them in.
// CI runs it on Linux under xvfb: on a desktop it would open a window (CLAUDE.md: not on the owner's machine).
import { resolve } from 'node:path';
import { runTests } from '@vscode/test-electron';

async function main(): Promise<void> {
  const extensionDevelopmentPath = resolve(__dirname, '../..');
  await runTests({
    extensionDevelopmentPath,
    extensionTestsPath: resolve(__dirname, 'suite/index.js'),
    launchArgs: ['--disable-extensions', '--disable-gpu'],
  });
}

main().catch(e => {
  console.error(e);
  process.exit(1);
});
