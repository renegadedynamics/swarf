// Runs the published trim probe under Node (check.sh): the same trimmed runtime and assemblies the browser would load,
// with no browser. Its exit code is the probe's; a probe that hangs fails after two minutes.
//
//   node tools/trim-check/run.mjs <publish folder> [aot]
import path from 'node:path';
import { pathToFileURL } from 'node:url';

setTimeout(() => {
  console.error('trim-probe: no answer in two minutes');
  process.exit(124);
}, 120_000).unref();

const framework = path.resolve(process.argv[2], 'wwwroot', '_framework', 'dotnet.js');
const { dotnet } = await import(pathToFileURL(framework).href);
const code = await dotnet.withApplicationArguments(...process.argv.slice(3)).run();
process.exit(code);
