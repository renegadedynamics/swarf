// Puts the web app's site together (web-app.md, step 2), as web.yml deploys it and for trying it locally with
// serve.mjs: the multithreaded build at the root, the single-threaded build under /basic/ (the fallback where the page
// can't be cross-origin isolated), the site's own pages from web/, the licence texts (LICENSE, NOTICE, and the LGPL 2.1
// and Open CASCADE exception under licences/, each checked to be there), and staticwebapp.config.json
// with its Content Security Policy completed. Only Node's own modules.
//
//   node tools/web/site.mjs <multithreaded wwwroot> [single-threaded wwwroot]
//
// The site is assembled in the multithreaded wwwroot. The policy allows scripts from the site only, so the inline
// import map the .NET SDK writes into each index.html is allowed by its hash; a build without one is an error, as the
// app wouldn't start under the policy.
import { readFile, writeFile, copyFile, cp, mkdir, readdir, rm, stat } from 'node:fs/promises';
import { createHash } from 'node:crypto';
import { brotliCompressSync, brotliDecompressSync } from 'node:zlib';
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
// The licence texts as plain files (C2): the site ships Kerf.Kernel compiled in, so it carries the LGPL 2.1, the Open
// CASCADE exception, Swarf's licence and NOTICE where the program is. About links to them by these names (About.cs).
await copyFile(join(repo, 'LICENSE'), join(root, 'LICENSE.txt'));
await copyFile(join(repo, 'NOTICE'), join(root, 'NOTICE.txt'));
await mkdir(join(root, 'licences'), { recursive: true });
for (const text of ['LGPL-2.1.txt', 'OCCT_LGPL_EXCEPTION.txt']) await copyFile(join(repo, 'licences', text), join(root, 'licences', text));
const licences = ['LICENSE.txt', 'NOTICE.txt', 'licences/LGPL-2.1.txt', 'licences/OCCT_LGPL_EXCEPTION.txt'];
for (const file of licences) {
  const size = await stat(join(root, file)).then(s => s.size, () => 0);
  if (size === 0) throw new Error(`The site has no ${file}: the licence texts must be served beside the program (C2).`);
}
// What the texts must say, so a file emptied or swapped by mistake is caught here rather than served.
const must = { 'licences/LGPL-2.1.txt': 'GNU LESSER GENERAL PUBLIC LICENSE', 'licences/OCCT_LGPL_EXCEPTION.txt': 'Open CASCADE exception',
               'LICENSE.txt': 'Apache License', 'NOTICE.txt': 'Kerf.Kernel' };
for (const [file, words] of Object.entries(must)) {
  if (!(await readFile(join(root, file), 'utf8')).includes(words)) throw new Error(`The site's ${file} doesn't say "${words}".`);
}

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

  // Tells main.js to ask for the Brotli copies, the only ones kept (below). The page's own Brotli copy is then out of date,
  // and the host would serve it in the page's place, so it goes.
  if (!html.includes('</title>')) throw new Error(`${index} has no title to put the mark after.`);
  await writeFile(index, html.replace('</title>', '</title>\n    <meta name="swarf-compressed" content="br">'));
  await rm(index + '.br', { force: true });
}

const config = (await readFile(join(web, 'staticwebapp.config.json'), 'utf8')).replace('%IMPORTMAP_HASHES%', hashes.join(' '));
if (config.includes('%')) throw new Error('staticwebapp.config.json has a placeholder left over.');
JSON.parse(config); // still valid JSON
await writeFile(join(root, 'staticwebapp.config.json'), config);

// A small file kept only as its Brotli copy too, open to all: web.yml asks the deployed site for it, so a host that doesn't
// serve them as the browser needs fails the deploy rather than leaving a page that can't start.
await writeFile(join(root, 'compressed-check.txt.br'), brotliCompressSync('Swarf\'s compressed files arrive unpacked.\n'));

// What the site doesn't need, and its size. Static Web Apps' Free plan refuses a site over 250 MB, and says so only as it
// deploys (v0.12.0-rc.1: 413 MB). The build's gzip copies go, and so do the source maps. So do the plain copies of the big
// files (.wasm and .dat), four fifths of what's left: every browser that can run Swarf takes the Brotli ones, which
// main.js asks for. Each is unpacked and compared first, as nothing else would be left to notice. A site still too big fails
// here, by name, before anything is sent.
const limit = 250 * 1024 * 1024;
let total = 0;
for (const entry of await readdir(root, { recursive: true, withFileTypes: true })) {
  if (!entry.isFile()) continue;
  const file = join(entry.parentPath, entry.name);
  if (/\.gz$|\.map(\.br)?$/.test(entry.name)) await rm(file);
  else if (/\.(wasm|dat)$/.test(entry.name)) {
    const packed = await readFile(file + '.br').catch(() => { throw new Error(`${file} has no Brotli copy, the only one the site keeps.`); });
    if (!brotliDecompressSync(packed).equals(await readFile(file))) throw new Error(`${file}.br doesn't unpack to ${file}.`);
    await rm(file);
  } else total += (await stat(file)).size;
}
const mb = bytes => (bytes / 1024 / 1024).toFixed(0);
if (total > limit) throw new Error(`The site is ${mb(total)} MB, over the ${mb(limit)} MB that Static Web Apps' Free plan takes (docs/web-app.md).`);
console.log(`site assembled in ${root}${basic ? ', with /basic/' : ''}; ${hashes.length} import map hash(es) in the policy; ${mb(total)} MB of the ${mb(limit)} MB allowed`);
