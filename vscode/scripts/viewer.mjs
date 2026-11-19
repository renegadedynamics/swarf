// Puts the viewer the extension shows into viewer/: Kerf.Swarf.Show.Web published (single-threaded, in its own clean
// folder, C4), and Swarf's icon. Needs .NET's wasm-tools workload, with Microsoft's SDK (conventions.md, C4).
//
//   node scripts/viewer.mjs            publishes the head
//   node scripts/viewer.mjs <wwwroot>  uses one already published (CI's artifact)
import { execFileSync } from 'node:child_process';
import { cp, rm, mkdtemp, access } from 'node:fs/promises';
import { join, resolve, dirname } from 'node:path';
import { tmpdir } from 'node:os';
import { fileURLToPath } from 'node:url';

const here = dirname(fileURLToPath(import.meta.url));
const extension = resolve(here, '..');
const repo = resolve(extension, '..');
let wwwroot = process.argv[2];
if (!wwwroot) {
  const out = await mkdtemp(join(tmpdir(), 'swarf-viewer-'));
  execFileSync('dotnet', ['publish', join(repo, 'src/Kerf.Swarf.Show.Web'), '-c', 'Release', '-o', out], { stdio: 'inherit' });
  wwwroot = join(out, 'wwwroot');
}

await access(join(wwwroot, 'index.html'));
await rm(join(extension, 'viewer'), { recursive: true, force: true });
// Only the Brotli files' originals: VS Code serves the files themselves, and the compressed copies would double the size.
await cp(wwwroot, join(extension, 'viewer'), { recursive: true, filter: f => !f.endsWith('.br') && !f.endsWith('.gz') });
await cp(join(repo, 'assets/logo/swarf-256.png'), join(extension, 'icon.png'));
console.log(`viewer/ from ${wwwroot}`);
