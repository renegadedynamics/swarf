// Puts the web app's site together (web-app.md, step 2), as web.yml deploys it and for trying it locally with
// serve.mjs: the multithreaded build at the root, the single-threaded build under /basic/ (the fallback where the page
// can't be cross-origin isolated), the site's own pages from web/, LICENSE and NOTICE, and staticwebapp.config.json
// with its Content Security Policy completed. Only Node's own modules.
//
//   node tools/web/site.mjs <multithreaded wwwroot> [single-threaded wwwroot]
//
// The site is assembled in the multithreaded wwwroot. The policy allows scripts from the site only, so the inline
// import map the .NET SDK writes into each index.html is allowed by its hash; a build without one is an error, as the
// app wouldn't start under the policy.
import { readFile, writeFile, copyFile, cp } from 'node:fs/promises';
import { createHash } from 'node:crypto';
import { join, dirname } from 'node:path';
import { fileURLToPath } from 'node:url';

const [root, basic] = process.argv.slice(2);
if (!root) {
  console.error('usage: node tools/web/site.mjs <multithreaded wwwroot> [single-threaded wwwroot]');
  process.exit(2);
}

const repo = join(dirname(fileURLToPath(import.meta.url)), '..', '..');
const web = join(repo, 'web');

if (basic) await cp(basic, join(root, 'basic'), { recursive: true });
for (const page of ['signin.html', 'privacy.html', 'licences.html', 'site.css']) await copyFile(join(web, page), join(root, page));
await copyFile(join(repo, 'LICENSE'), join(root, 'LICENSE.txt'));
await copyFile(join(repo, 'NOTICE'), join(root, 'NOTICE.txt'));

const hashes = [];
for (const index of [join(root, 'index.html'), ...(basic ? [join(root, 'basic', 'index.html')] : [])]) {
  const html = await readFile(index, 'utf8');
  const map = /<script type="importmap">([\s\S]*?)<\/script>/.exec(html);
  if (!map) throw new Error(`${index} has no import map; the Content Security Policy's hashes can't be worked out.`);
  // The browser hashes the script as parsed: HTML turns CRLF (Windows' publish) into LF first.
  hashes.push(`'sha256-${createHash('sha256').update(map[1].replace(/\r\n?/g, '\n'), 'utf8').digest('base64')}'`);
  if (/<script(?![^>]*\bsrc=)(?![^>]*type="importmap")[^>]*>/.test(html)) {
    throw new Error(`${index} has an inline script besides its import map, which the Content Security Policy would block.`);
  }
}

const config = (await readFile(join(web, 'staticwebapp.config.json'), 'utf8')).replace('%IMPORTMAP_HASHES%', hashes.join(' '));
if (config.includes('%')) throw new Error('staticwebapp.config.json has a placeholder left over.');
JSON.parse(config); // still valid JSON
await writeFile(join(root, 'staticwebapp.config.json'), config);
console.log(`site assembled in ${root}${basic ? ', with /basic/' : ''}; ${hashes.length} import map hash(es) in the policy`);
