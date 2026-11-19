// The mocha runner VS Code's test host calls.
import { resolve } from 'node:path';
import Mocha from 'mocha';

export function run(): Promise<void> {
  const mocha = new Mocha({ ui: 'tdd', timeout: 60000 });
  mocha.addFile(resolve(__dirname, 'extension.test.js'));
  return new Promise((done, fail) => mocha.run(failures => (failures > 0 ? fail(new Error(`${failures} tests failed.`)) : done())));
}
