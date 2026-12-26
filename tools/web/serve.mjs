// Serves a folder on localhost with the web app's headers (COOP and COEP), for trying a build locally, as Azure Static
// Web Apps serves it. A site put together by site.mjs has its staticwebapp.config.json: its global headers are used
// then, the Content Security Policy included (sign-in isn't: that's Azure's). Only Node's own modules.
//
//   node tools/web/serve.mjs <published wwwroot> [port, default 8099]
import { createServer } from 'node:http';
import { readFile } from 'node:fs/promises';
import { join, extname, normalize } from 'node:path';

const [root, port = '8099'] = process.argv.slice(2);
const config = await readFile(join(root, 'staticwebapp.config.json'), 'utf8').then(JSON.parse, () => null);
const headers = config?.globalHeaders ?? { 'Cross-Origin-Opener-Policy': 'same-origin', 'Cross-Origin-Embedder-Policy': 'require-corp' };
const types = { '.html': 'text/html', '.js': 'text/javascript', '.mjs': 'text/javascript', '.wasm': 'application/wasm',
  '.json': 'application/json', '.css': 'text/css', '.txt': 'text/plain', '.svg': 'image/svg+xml', '.ico': 'image/x-icon', '.dat': 'application/octet-stream' };
createServer(async (req, res) => {
  const path = decodeURIComponent(new URL(req.url, 'http://x').pathname);
  const file = normalize(join(root, path.endsWith('/') ? path + 'index.html' : path));
  if (!file.startsWith(normalize(root))) { res.writeHead(403).end(); return; }
  try {
    const body = await readFile(file);
    res.writeHead(200, {
      'Content-Type': types[extname(file)] ?? 'application/octet-stream', ...headers, 'Cache-Control': 'no-store',
      // As the site's configuration has Azure do.
      ...(extname(file) === '.br' ? { 'Content-Encoding': 'br' } : {}),
    });
    res.end(body);
  } catch { res.writeHead(404).end(); }
}).listen(Number(port), '127.0.0.1', () => console.log(`serving ${root} on http://127.0.0.1:${port}`));
